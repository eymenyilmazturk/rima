using System;
using System.Runtime.InteropServices;

namespace Rima
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom
    {
    }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection c);
        [PreserveSig]
        int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d);
        [PreserveSig]
        int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice d);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig]
        int GetCount(out int n);
        [PreserveSig]
        int Item(int i, out IMMDevice d);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        void _1();
        [PreserveSig]
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig]
        int GetState(out int s);
    }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        void _0();
        void _1();
        void _2();
        void _3();
        [PreserveSig]
        int SetMasterVolumeLevelScalar(float v, ref Guid ctx);
        void _5();
        [PreserveSig]
        int GetMasterVolumeLevelScalar(out float v);
        void _7();
        void _8();
        void _9();
        void _10();
        [PreserveSig]
        int SetMute(int m, ref Guid ctx);
        [PreserveSig]
        int GetMute(out int m);
    }

    // The volume of the default output, the same one the volume keys and the taskbar change.
    static class SystemVolume
    {
        static Guid none = Guid.Empty;

        static IAudioEndpointVolume Open()
        {
            IMMDevice d;
            object o;
            var e = (IMMDeviceEnumerator) new MMDeviceEnumeratorCom();
            if (e.GetDefaultAudioEndpoint(0, 1, out d) != 0) return null;
            var iid = typeof(IAudioEndpointVolume).GUID;
            return d.Activate(ref iid, 23, IntPtr.Zero, out o) == 0 ? (IAudioEndpointVolume)o : null;
        }

        // 0..1, or -1 without an output device. Muted counts as 0.
        public static float Get()
        {
            try
            {
                var v = Open();
                float x;
                int m;
                if (v == null || v.GetMasterVolumeLevelScalar(out x) != 0) return -1;
                return v.GetMute(out m) == 0 && m != 0 ? 0 : x;
            }
            catch
            {
                return -1;
            }
        }
        public static void Set(float x)
        {
            try
            {
                var v = Open();
                if (v == null) return;
                v.SetMasterVolumeLevelScalar(Math.Max(0, Math.Min(1, x)), ref none);
                if (x > 0) v.SetMute(0, ref none);
            }
            catch { }
        }
    }
}
