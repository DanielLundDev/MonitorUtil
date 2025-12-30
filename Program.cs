using System;
using System.Runtime.InteropServices;

class Program
{
    // --- Win32 structs / constants ---
    private const int ENUM_CURRENT_SETTINGS = -1;

    private const int DM_DISPLAYORIENTATION = 0x00000080;
    private const int DM_PELSWIDTH = 0x00080000;
    private const int DM_PELSHEIGHT = 0x00100000;

    private const int CDS_UPDATEREGISTRY = 0x00000001;
    private const int CDS_RESET = 0x40000000;

    private const int DISP_CHANGE_SUCCESSFUL = 0;
    private const int DISP_CHANGE_RESTART = 1;
    private const int DISP_CHANGE_FAILED = -1;
    private const int DISP_CHANGE_BADMODE = -2;
    private const int DISP_CHANGE_NOTUPDATED = -3;
    private const int DISP_CHANGE_BADFLAGS = -4;
    private const int DISP_CHANGE_BADPARAM = -5;
    private const int DISP_CHANGE_BADDUALVIEW = -6;

    private const int EDD_GET_DEVICE_INTERFACE_NAME = 0x00000001;
    private const int DISPLAY_DEVICE_PRIMARY_DEVICE = 0x00000004;
    private const int DISPLAY_DEVICE_ACTIVE = 0x00000001;

    private enum DMDO : int
    {
        Default = 0,   // landscape
        Rotate90 = 1,  // portrait
        Rotate180 = 2,
        Rotate270 = 3
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct DEVMODE
    {
        private const int CCHDEVICENAME = 32;
        private const int CCHFORMNAME = 32;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCHDEVICENAME)]
        public string dmDeviceName;
        public short dmSpecVersion;
        public short dmDriverVersion;
        public short dmSize;
        public short dmDriverExtra;
        public int dmFields;

        public int dmPositionX;
        public int dmPositionY;
        public int dmDisplayOrientation;
        public int dmDisplayFixedOutput;

        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCHFORMNAME)]
        public string dmFormName;
        public short dmLogPixels;

        public int dmBitsPerPel;
        public int dmPelsWidth;
        public int dmPelsHeight;
        public int dmDisplayFlags;
        public int dmDisplayFrequency;

        public int dmICMMethod;
        public int dmICMIntent;
        public int dmMediaType;
        public int dmDitherType;
        public int dmReserved1;
        public int dmReserved2;

        public int dmPanningWidth;
        public int dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Ansi)]
    private static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Ansi)]
    private static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

    [DllImport("user32.dll", CharSet = CharSet.Ansi)]
    private static extern int ChangeDisplaySettingsEx(string lpszDeviceName, ref DEVMODE lpDevMode, IntPtr hwnd, int dwFlags, IntPtr lParam);

    static int Main(string[] args)
    {
        if (args.Length != 1)
        {
            Console.WriteLine("Usage: MonitorUtil.exe landscape|portrait|landscape180|portrait270");
            return 2;
        }

        string mode = args[0].Trim().ToLowerInvariant();
        DMDO target = mode switch
        {
            "landscape" => DMDO.Default,
            "portrait" => DMDO.Rotate90,
            "landscape180" => DMDO.Rotate180,
            "portrait270" => DMDO.Rotate270,
            _ => throw new ArgumentException("Unknown mode.")
        };

        string primary = GetPrimaryDisplayName();
        if (primary == null)
        {
            Console.WriteLine("Could not find primary display.");
            return 3;
        }

        Console.WriteLine($"Primary display: {primary}");

        var dm = new DEVMODE();
        dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));

        if (!EnumDisplaySettings(primary, ENUM_CURRENT_SETTINGS, ref dm))
        {
            Console.WriteLine("EnumDisplaySettings failed.");
            return 4;
        }

        Console.WriteLine($"Current: {Describe(dm)}");

        int oldOri = dm.dmDisplayOrientation;
        int newOri = (int)target;

        bool oldIsPortrait = (oldOri == (int)DMDO.Rotate90 || oldOri == (int)DMDO.Rotate270);
        bool newIsPortrait = (newOri == (int)DMDO.Rotate90 || newOri == (int)DMDO.Rotate270);

        // Windows expects width/height swapped when toggling between portrait<->landscape
        if (oldIsPortrait != newIsPortrait)
        {
            int tmp = dm.dmPelsWidth;
            dm.dmPelsWidth = dm.dmPelsHeight;
            dm.dmPelsHeight = tmp;
            dm.dmFields |= (DM_PELSWIDTH | DM_PELSHEIGHT);
        }

        dm.dmDisplayOrientation = newOri;
        dm.dmFields |= DM_DISPLAYORIENTATION;

        int rc = ChangeDisplaySettingsEx(primary, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY | CDS_RESET, IntPtr.Zero);

        Console.WriteLine($"ChangeDisplaySettingsEx rc={rc} ({Explain(rc)})");

        return rc == DISP_CHANGE_SUCCESSFUL ? 0 : 1;
    }

    private static string GetPrimaryDisplayName()
    {
        uint i = 0;
        var dd = new DISPLAY_DEVICE();
        dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));

        while (EnumDisplayDevices(null, i, ref dd, EDD_GET_DEVICE_INTERFACE_NAME))
        {
            bool isActive = (dd.StateFlags & DISPLAY_DEVICE_ACTIVE) != 0;
            bool isPrimary = (dd.StateFlags & DISPLAY_DEVICE_PRIMARY_DEVICE) != 0;

            if (isActive && isPrimary && !string.IsNullOrWhiteSpace(dd.DeviceName))
                return dd.DeviceName;

            i++;
            dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
        }

        return null;
    }

    private static string Describe(DEVMODE dm)
    {
        return $"WxH={dm.dmPelsWidth}x{dm.dmPelsHeight}, ori={dm.dmDisplayOrientation}";
    }

    private static string Explain(int rc) => rc switch
    {
        DISP_CHANGE_SUCCESSFUL => "SUCCESSFUL",
        DISP_CHANGE_RESTART => "RESTART_REQUIRED",
        DISP_CHANGE_FAILED => "FAILED",
        DISP_CHANGE_BADMODE => "BADMODE",
        DISP_CHANGE_NOTUPDATED => "NOTUPDATED",
        DISP_CHANGE_BADFLAGS => "BADFLAGS",
        DISP_CHANGE_BADPARAM => "BADPARAM",
        DISP_CHANGE_BADDUALVIEW => "BADDUALVIEW",
        _ => "UNKNOWN"
    };
}
