using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Rima
{
    static class WinRt
    {
        public static Task<T> Go<T>(this IAsyncOperation<T> op)
        {
            var t = new TaskCompletionSource<T>();
            op.Completed = (o, s) =>
            {
                try
                {
                    if (s == AsyncStatus.Completed)
                        t.TrySetResult(o.GetResults());
                    else if (s == AsyncStatus.Canceled)
                        t.TrySetCanceled();
                    else
                        t.TrySetException(o.ErrorCode ?? new Exception("WinRT"));
                }
                catch (Exception e)
                {
                    t.TrySetException(e);
                }
            };
            return t.Task;
        }
    }

    // A snapshot of the current track. Immutable; every change produces a new one.
    sealed class Track
    {
        public string App = "", Aumid = "", Title = "", Artist = "", Album = "";
        public byte[] Art;
        public int ArtId;
        public bool Playing, CanPlay, CanNext, CanPrev, CanSeek, CanShuffle, CanRepeat, Shuffle;
        public int Repeat; // 0 off, 1 one song, 2 whole list
        public double Pos, Dur, Rate = 1;
        public DateTime At;
        public string Key { get { return App + "|" + Title + "|" + Artist + "|" + Album; } }
        public double Now
        {
            get
            {
                double p = Playing ? Pos + (DateTime.UtcNow - At).TotalSeconds * Rate : Pos;
                return Math.Max(0, Dur > 0 ? Math.Min(Dur, p) : p);
            }
        }
        public Track Copy()
        {
            return (Track)MemberwiseClone();
        }
    }

    // Watches the Windows media sessions and shows only the app that is allowed.
    sealed class Media
    {
        public volatile Track Current; // null when nothing is playing
        public event Action Changed;
        GlobalSystemMediaTransportControlsSessionManager mgr;
        GlobalSystemMediaTransportControlsSession ses;
        string sesId = "";
        readonly SemaphoreSlim kick = new SemaphoreSlim(0, 1);
        volatile bool propsDirty = true;
        DateTime propsAt, trackAt, holdUntil, seekAt;
        string lastKey;
        int artSeq;
        byte[] lastArt;
        double seenPos = -1;
        DateTime seenAt;

        public void Start()
        {
            Store.Changed += Kick;
            Task.Run((Func<Task>)Run);
        }
        void Kick()
        {
            try
            {
                kick.Release();
            }
            catch (SemaphoreFullException) { }
        }

        int fails;
        async Task Run()
        {
            while (true)
            {
                bool fail = false;
                try
                {
                    if (mgr == null)
                    {
                        mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().Go();
                        mgr.SessionsChanged += (a, b) => Kick();
                        mgr.CurrentSessionChanged += (a, b) => Kick();
                    }
                    await Refresh();
                    fails = 0;
                }
                catch (Exception e)
                {
                    // occasional errors are normal while apps open and close; reconnecting clears them
                    if (++fails == 5) Program.Log(e);
                    fail = true;
                }
                if (fail)
                {
                    mgr = null;
                    ses = null;
                    sesId = "";
                    await Task.Delay(600);
                }
                await kick.WaitAsync(1000);
            }
        }

        public static bool Allowed(string key)
        {
            string a = Store.Current.App;
            return a == "*" || (a == "" ? !Apps.IsBrowser(key) : key == a);
        }
        static bool IsPlaying(GlobalSystemMediaTransportControlsSession s)
        {
            try
            {
                return s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            }
            catch
            {
                return false;
            }
        }

        // The playing session first; if none is playing, the one being shown, then the one Windows prefers.
        GlobalSystemMediaTransportControlsSession Pick()
        {
            var ok = new List<GlobalSystemMediaTransportControlsSession>();
            foreach (var s in mgr.GetSessions())
                if (Allowed(Apps.KeyOf(s.SourceAppUserModelId))) ok.Add(s);
            if (ok.Count == 0) return null;
            var same = ok.Find(s => s.SourceAppUserModelId == sesId);
            if (same != null && IsPlaying(same)) return same;
            foreach (var s in ok)
                if (IsPlaying(s)) return s;
            if (same != null) return same;
            var c = mgr.GetCurrentSession();
            string id = c == null ? "" : c.SourceAppUserModelId;
            return ok.Find(s => s.SourceAppUserModelId == id) ?? ok[0];
        }

        async Task Refresh()
        {
            var s = Pick();
            if (s == null)
            {
                ses = null;
                sesId = "";
                lastKey = null;
                if (Current != null)
                {
                    Current = null;
                    Fire();
                }
                return;
            }
            string id = s.SourceAppUserModelId;
            if (ses == null || id != sesId || !ReferenceEquals(ses, s))
            {
                if (id != sesId)
                {
                    lastKey = null;
                    seenPos = -1;
                }
                ses = s;
                sesId = id;
                propsDirty = true;
                s.MediaPropertiesChanged += (a, b) =>
                {
                    propsDirty = true;
                    Kick();
                };
                s.PlaybackInfoChanged += (a, b) => Kick();
                s.TimelinePropertiesChanged += (a, b) => Kick();
            }
            var old = Current;
            var t = new Track { App = Apps.KeyOf(id), Aumid = id };
            var now = DateTime.UtcNow;
            if (propsDirty || old == null || old.Aumid != id || (now - propsAt).TotalSeconds > 4)
            {
                propsDirty = false;
                propsAt = now;
                var p = await s.TryGetMediaPropertiesAsync().Go();
                t.Title = p.Title ?? "";
                t.Artist = p.Artist ?? "";
                t.Album = p.AlbumTitle ?? "";
                // Apple Music puts "Artist — Album" in the artist field.
                int dash = t.Artist.IndexOf(" — ");
                if (t.App == "applemusic" && dash > 0)
                {
                    if (t.Album == "") t.Album = t.Artist.Substring(dash + 3);
                    t.Artist = t.Artist.Substring(0, dash);
                }
                byte[] art = null;
                if (p.Thumbnail != null) try
                    {
                        art = await Read(p.Thumbnail);
                    }
                    catch { }
                bool sameTrack = old != null && old.Key == t.Key;
                if (art == null && sameTrack) art = lastArt;
                if (!Same(art, lastArt))
                {
                    lastArt = art;
                    artSeq++;
                }
                if (t.Title == "" && old != null && old.Aumid == id)
                {
                    // briefly empty while the track changes
                    t.Title = old.Title;
                    t.Artist = old.Artist;
                    t.Album = old.Album;
                }
            }
            else
            {
                t.Title = old.Title;
                t.Artist = old.Artist;
                t.Album = old.Album;
            }
            t.Art = lastArt;
            t.ArtId = artSeq;
            if (t.Title == "")
            {
                if (Current != null)
                {
                    Current = null;
                    Fire();
                }
                return;
            }

            var pi = s.GetPlaybackInfo();
            var c = pi.Controls;
            t.Playing = pi.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            t.CanPlay = c.IsPlayPauseToggleEnabled || c.IsPlayEnabled || c.IsPauseEnabled;
            t.CanNext = c.IsNextEnabled;
            t.CanPrev = c.IsPreviousEnabled;
            t.CanSeek = c.IsPlaybackPositionEnabled;
            t.CanShuffle = c.IsShuffleEnabled;
            t.CanRepeat = c.IsRepeatEnabled;
            t.Shuffle = pi.IsShuffleActive == true;
            t.Repeat = pi.AutoRepeatMode.HasValue ? (int)pi.AutoRepeatMode.Value : 0;
            t.Rate = pi.PlaybackRate.HasValue && pi.PlaybackRate.Value > 0 ? pi.PlaybackRate.Value : 1;
            if (t.Key != lastKey)
            {
                trackAt = lastKey == null ? DateTime.MinValue : now;
                lastKey = t.Key;
                holdUntil = DateTime.MinValue;
            }

            var tl = s.GetTimelineProperties();
            t.Dur = Math.Max(0, (tl.EndTime - tl.StartTime).TotalSeconds);
            double pos = (tl.Position - tl.StartTime).TotalSeconds;
            DateTime at = tl.LastUpdatedTime.UtcDateTime;
            if (pos != seenPos)
            {
                seenPos = pos;
                seenAt = now;
            }
            if (at.Year < 2000 || at > now.AddSeconds(1)) at = seenAt; // apps that don't provide a timestamp
            if (old != null && now < holdUntil && at < seekAt && old.Key == t.Key)
            {
                // we just seeked; ignore the old position until a new one arrives
                t.Pos = old.Now;
                t.At = now;
            }
            else if (trackAt != DateTime.MinValue && at < trackAt.AddSeconds(-2))
            {
                // the timeline still belongs to the previous song
                t.Pos = 0;
                t.At = trackAt;
                if (!t.Playing) t.At = now;
            }
            else
            {
                t.Pos = pos;
                t.At = at;
            }
            Current = t;
            Fire();
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a == b) return true;
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }
        static async Task<byte[]> Read(IRandomAccessStreamReference f)
        {
            using (var r = await f.OpenReadAsync().Go())
            {
                if (r.Size == 0 || r.Size > 20000000) return null;
                using (var d = new DataReader(r))
                {
                    uint n = await d.LoadAsync((uint)r.Size).Go();
                    var b = new byte[n];
                    d.ReadBytes(b);
                    return b;
                }
            }
        }
        void Fire()
        {
            var c = Changed;
            if (c != null) c();
        }

        // ---- Commands: shown at once, then confirmed by the app ----
        void Local(Action<Track> change)
        {
            var t = Current;
            if (t == null) return;
            t = t.Copy();
            change(t);
            Current = t;
            Fire();
        }
        async void Do(Func<GlobalSystemMediaTransportControlsSession, IAsyncOperation<bool>> f)
        {
            var s = ses;
            if (s == null) return;
            try
            {
                await f(s).Go();
            }
            catch (Exception e)
            {
                Program.Log(e);
            }
            Kick();
        }
        public void Toggle()
        {
            Local(t =>
            {
                t.Pos = t.Now;
                t.At = DateTime.UtcNow;
                t.Playing = !t.Playing;
            });
            Do(s => s.TryTogglePlayPauseAsync());
        }
        public void Next()
        {
            Do(s => s.TrySkipNextAsync());
        }
        public void Prev()
        {
            Do(s => s.TrySkipPreviousAsync());
        }
        public void Seek(double sec)
        {
            var c = Current;
            if (c == null || !c.CanSeek) return;
            seekAt = DateTime.UtcNow;
            holdUntil = seekAt.AddSeconds(8);
            Local(t =>
            {
                t.Pos = sec;
                t.At = DateTime.UtcNow;
            });
            long ticks = (long)(sec * 1e7);
            Do(s => s.TryChangePlaybackPositionAsync(ticks));
        }
        public void Shuffle()
        {
            var c = Current;
            if (c == null) return;
            bool v = !c.Shuffle;
            Local(t => t.Shuffle = v);
            Do(s => s.TryChangeShuffleActiveAsync(v));
        }
        public void Repeat()
        {
            var c = Current;
            if (c == null) return;
            int v = c.Repeat == 0 ? 2 : c.Repeat == 2 ? 1 : 0;
            Local(t => t.Repeat = v);
            Do(s => s.TryChangeAutoRepeatModeAsync((MediaPlaybackAutoRepeatMode)v));
        }
    }
}
