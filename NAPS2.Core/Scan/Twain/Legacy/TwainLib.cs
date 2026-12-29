using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NAPS2.Scan.Twain.Legacy
{
    internal enum TwainCommand
    {
        Not = -1,
        Null = 0,
        TransferReady = 1,
        CloseRequest = 2,
        CloseOk = 3,
        DeviceEvent = 4
    }

    internal class Twain
    {
        private const short COUNTRY_USA = 1;
        private const short LANGUAGE_USA = 13;
        private readonly TwIdentity appid;
        private readonly TwIdentity srcds;
        private TwEvent evtmsg;
        private IntPtr hwnd;
        private WINMSG winmsg;

        public Twain()
        {
            appid = new TwIdentity
                {
                    Id = IntPtr.Zero,
                    Version =
                        {
                            MajorNum = 1,
                            MinorNum = 1,
                            Language = LANGUAGE_USA,
                            Country = COUNTRY_USA,
                            Info = "Hack 1"
                        },
                    ProtocolMajor = TwProtocol.MAJOR,
                    ProtocolMinor = TwProtocol.MINOR,
                    SupportedGroups = (int)(TwDG.Image | TwDG.Control),
                    Manufacturer = "NETMaster",
                    ProductFamily = "Freeware",
                    ProductName = "Hack"
                };

            srcds = new TwIdentity { Id = IntPtr.Zero };

            evtmsg.EventPtr = Marshal.AllocHGlobal(Marshal.SizeOf(winmsg));
        }

        public static int ScreenBitDepth
        {
            get
            {
                IntPtr screenDC = CreateDC("DISPLAY", null, null, IntPtr.Zero);
                int bitDepth = GetDeviceCaps(screenDC, 12);
                bitDepth *= GetDeviceCaps(screenDC, 14);
                DeleteDC(screenDC);
                return bitDepth;
            }
        }

        ~Twain()
        {
            Marshal.FreeHGlobal(evtmsg.EventPtr);
        }

        public bool Init(IntPtr hwndp)
        {
            Finish();
            TwainLog.Write($"application identity: {Describe(appid, true)}");
            TwReturnCode returnCode = DSMparent(appid, IntPtr.Zero, TwDG.Control, TwData.Parent, TwMessageCode.OpenDSM, ref hwndp);
            if (returnCode == TwReturnCode.Success)
            {
                returnCode = DSMident(appid, IntPtr.Zero, TwDG.Control, TwData.Identity, TwMessageCode.GetFirst, srcds);
                if (returnCode == TwReturnCode.Success)
                {
                    hwnd = hwndp;
                    return true;
                }
                else
                {
                    returnCode = DSMparent(appid, IntPtr.Zero, TwDG.Control, TwData.Parent, TwMessageCode.CloseDSM, ref hwndp);
                    return false;
                }
            }
            return false;
        }

        public bool GetFirst()
        {
            TwReturnCode returnCode;
            CloseSrc();
            if (appid.Id == IntPtr.Zero)
            {
                Init(hwnd);
                if (appid.Id == IntPtr.Zero)
                    return false;
            }
            returnCode = DSMident(appid, IntPtr.Zero, TwDG.Control, TwData.Identity, TwMessageCode.GetFirst, srcds);
            return returnCode == TwReturnCode.Success;
        }

        public bool GetNext()
        {
            TwReturnCode returnCode = DSMident(appid, IntPtr.Zero, TwDG.Control, TwData.Identity, TwMessageCode.GetNext, srcds);
            return returnCode == TwReturnCode.Success;
        }

        public bool Select()
        {
            TwReturnCode returnCode;
            CloseSrc();
            if (appid.Id == IntPtr.Zero)
            {
                Init(hwnd);
                if (appid.Id == IntPtr.Zero)
                    return false;
            }
            returnCode = DSMident(appid, IntPtr.Zero, TwDG.Control, TwData.Identity, TwMessageCode.UserSelect, srcds);
            return returnCode == TwReturnCode.Success;
        }

        public bool SelectByName(string name)
        {
            if (srcds.ProductName == name)
            {
                return true;
            }
            var rc = TwReturnCode.Success;
            while (rc == TwReturnCode.Success)
            {
                rc = DSMident(appid, IntPtr.Zero, TwDG.Control, TwData.Identity, TwMessageCode.GetNext, srcds);
                if (srcds.ProductName == name)
                {
                    return true;
                }
            }
            return false;
        }

        public string GetCurrentName() => srcds.ProductName;

        public bool Acquire()
        {
            TwReturnCode returnCode;
            CloseSrc();
            if (appid.Id == IntPtr.Zero)
            {
                Init(hwnd);
                if (appid.Id == IntPtr.Zero)
                    throw new InvalidOperationException("Init call falied");
            }
            returnCode = DSMident(appid, IntPtr.Zero, TwDG.Control, TwData.Identity, TwMessageCode.OpenDS, srcds);
            if (returnCode != TwReturnCode.Success)
                throw new InvalidOperationException("DSMident call falied");
            TwainLog.WriteLoadedTwainModules();

            var guif = new TwUserInterface
            {
                ShowUI = 1,
                ModalUI = 1,
                ParentHand = hwnd
            };
            returnCode = DSuserif(appid, srcds, TwDG.Control, TwData.UserInterface, TwMessageCode.EnableDS, guif);
            if (returnCode != TwReturnCode.Success)
            {
                CloseSrc();
                if (returnCode == TwReturnCode.Cancel)
                {
                    return false;
                }
                throw new InvalidOperationException("DSuserif call falied");
            }
            return true;
        }

        public ArrayList TransferPictures()
        {
            var pics = new ArrayList();
            if (srcds.Id == IntPtr.Zero)
                return pics;

            TwReturnCode returnCode;
            IntPtr hbitmap = IntPtr.Zero;
            var pxfr = new TwPendingXfers();

            do
            {
                pxfr.Count = 0;
                hbitmap = IntPtr.Zero;

                var iinf = new TwImageInfo();
                returnCode = DSiinf(appid, srcds, TwDG.Image, TwData.ImageInfo, TwMessageCode.Get, iinf);
                if (returnCode != TwReturnCode.Success)
                {
                    CloseSrc();
                    return pics;
                }

                returnCode = DSixfer(appid, srcds, TwDG.Image, TwData.ImageNativeXfer, TwMessageCode.Get, ref hbitmap);
                if (returnCode != TwReturnCode.XferDone)
                {
                    CloseSrc();
                    return pics;
                }

                returnCode = DSpxfer(appid, srcds, TwDG.Control, TwData.PendingXfers, TwMessageCode.EndXfer, pxfr);
                if (returnCode != TwReturnCode.Success)
                {
                    CloseSrc();
                    return pics;
                }

                pics.Add(hbitmap);
            }
            while (pxfr.Count != 0);

            returnCode = DSpxfer(appid, srcds, TwDG.Control, TwData.PendingXfers, TwMessageCode.Reset, pxfr);
            return pics;
        }

        public TwainCommand PassMessage(ref Message m)
        {
            if (srcds.Id == IntPtr.Zero)
                return TwainCommand.Not;

            int pos = GetMessagePos();

            winmsg.hwnd = m.HWnd;
            winmsg.message = m.Msg;
            winmsg.wParam = m.WParam;
            winmsg.lParam = m.LParam;
            winmsg.time = GetMessageTime();
            winmsg.x = (short)pos;
            winmsg.y = (short)(pos >> 16);

            Marshal.StructureToPtr(winmsg, evtmsg.EventPtr, false);
            evtmsg.Message = 0;
            TwReturnCode returnCode = DSevent(appid, srcds, TwDG.Control, TwData.Event, TwMessageCode.ProcessEvent, ref evtmsg);
            if (returnCode == TwReturnCode.NotDSEvent)
                return TwainCommand.Not;
            if (evtmsg.Message == (short)TwMessageCode.XFerReady)
                return TwainCommand.TransferReady;
            if (evtmsg.Message == (short)TwMessageCode.CloseDSReq)
                return TwainCommand.CloseRequest;
            if (evtmsg.Message == (short)TwMessageCode.CloseDSOK)
                return TwainCommand.CloseOk;
            if (evtmsg.Message == (short)TwMessageCode.DeviceEvent)
                return TwainCommand.DeviceEvent;

            return TwainCommand.Null;
        }

        public void CloseSrc()
        {
            TwReturnCode returnCode;
            if (srcds.Id != IntPtr.Zero)
            {
                var guif = new TwUserInterface();
                returnCode = DSuserif(appid, srcds, TwDG.Control, TwData.UserInterface, TwMessageCode.DisableDS, guif);
                returnCode = DSMident(appid, IntPtr.Zero, TwDG.Control, TwData.Identity, TwMessageCode.CloseDS, srcds);
            }
        }

        public void Finish()
        {
            TwReturnCode returnCode;
            CloseSrc();
            if (appid.Id != IntPtr.Zero)
                returnCode = DSMparent(appid, IntPtr.Zero, TwDG.Control, TwData.Parent, TwMessageCode.CloseDSM, ref hwnd);
            appid.Id = IntPtr.Zero;
        }

        // ------ Every call goes through these methods, which write it to the TWAIN log when the user enabled it (TwainLog):
        private static TwReturnCode DSMparent(TwIdentity origin, IntPtr zeroptr, TwDG dg, TwData data, TwMessageCode messageCode, ref IntPtr refptr)
        {
            LogCall(dg, data, messageCode, refptr);
            var timer = Stopwatch.StartNew();
            TwReturnCode returnCode = NativeDSMparent(origin, zeroptr, dg, data, messageCode, ref refptr);
            LogResult(origin, null, returnCode, timer, refptr);
            return returnCode;
        }

        private static TwReturnCode DSMident(TwIdentity origin, IntPtr zeroptr, TwDG dg, TwData data, TwMessageCode messageCode, TwIdentity idds)
        {
            LogCall(dg, data, messageCode, idds);
            var timer = Stopwatch.StartNew();
            TwReturnCode returnCode = NativeDSMident(origin, zeroptr, dg, data, messageCode, idds);
            LogResult(origin, null, returnCode, timer, idds);
            return returnCode;
        }

        private static TwReturnCode DSuserif(TwIdentity origin, TwIdentity dest, TwDG dg, TwData data, TwMessageCode messageCode, TwUserInterface guif)
        {
            LogCall(dg, data, messageCode, guif);
            var timer = Stopwatch.StartNew();
            TwReturnCode returnCode = NativeDSuserif(origin, dest, dg, data, messageCode, guif);
            LogResult(origin, dest, returnCode, timer, guif);
            return returnCode;
        }

        private static TwReturnCode DSevent(TwIdentity origin, TwIdentity dest, TwDG dg, TwData data, TwMessageCode messageCode, ref TwEvent evt)
        {
            TwReturnCode returnCode = NativeDSevent(origin, dest, dg, data, messageCode, ref evt);
            // One call for each Windows message: only the ones where the driver says something are written
            if (TwainLog.IsActive && evt.Message != 0)
            {
                TwainLog.Write($"event {(TwMessageCode)evt.Message} -> {returnCode}");
            }
            return returnCode;
        }

        private static TwReturnCode DScap(TwIdentity origin, TwIdentity dest, TwDG dg, TwData data, TwMessageCode messageCode, TwCapability capa)
        {
            LogCall(dg, data, messageCode, capa);
            var timer = Stopwatch.StartNew();
            TwReturnCode returnCode = NativeDScap(origin, dest, dg, data, messageCode, capa);
            LogResult(origin, dest, returnCode, timer, capa);
            return returnCode;
        }

        private static TwReturnCode DSiinf(TwIdentity origin, TwIdentity dest, TwDG dg, TwData data, TwMessageCode messageCode, TwImageInfo imginf)
        {
            LogCall(dg, data, messageCode, imginf);
            var timer = Stopwatch.StartNew();
            TwReturnCode returnCode = NativeDSiinf(origin, dest, dg, data, messageCode, imginf);
            LogResult(origin, dest, returnCode, timer, imginf);
            return returnCode;
        }

        private static TwReturnCode DSixfer(TwIdentity origin, TwIdentity dest, TwDG dg, TwData data, TwMessageCode messageCode, ref IntPtr hbitmap)
        {
            LogCall(dg, data, messageCode, hbitmap);
            var timer = Stopwatch.StartNew();
            TwReturnCode returnCode = NativeDSixfer(origin, dest, dg, data, messageCode, ref hbitmap);
            LogResult(origin, dest, returnCode, timer, hbitmap);
            return returnCode;
        }

        private static TwReturnCode DSpxfer(TwIdentity origin, TwIdentity dest, TwDG dg, TwData data, TwMessageCode messageCode, TwPendingXfers pxfr)
        {
            LogCall(dg, data, messageCode, pxfr);
            var timer = Stopwatch.StartNew();
            TwReturnCode returnCode = NativeDSpxfer(origin, dest, dg, data, messageCode, pxfr);
            LogResult(origin, dest, returnCode, timer, pxfr);
            return returnCode;
        }

        private static void LogCall(TwDG dg, TwData data, TwMessageCode messageCode, object value)
        {
            if (TwainLog.IsActive)
            {
                // Written before the call: if the driver hangs or crashes, the last line shows where
                TwainLog.Write($"call {dg} / {data} / {messageCode}  {Describe(value, false)}");
            }
        }

        private static void LogResult(TwIdentity origin, TwIdentity dest, TwReturnCode returnCode, Stopwatch timer, object value)
        {
            if (!TwainLog.IsActive)
            {
                return;
            }
            TwainLog.Write($"  -> {returnCode} ({timer.ElapsedMilliseconds} ms)  {Describe(value, true)}");
            if (returnCode == TwReturnCode.Failure || returnCode == TwReturnCode.CheckStatus)
            {
                // The reason of the failure. This call is only made when the log is on.
                var status = new TwStatus();
                TwReturnCode statusCode = dest == null
                    ? NativeDSMstatus(origin, IntPtr.Zero, TwDG.Control, TwData.Status, TwMessageCode.Get, status)
                    : NativeDSstatus(origin, dest, TwDG.Control, TwData.Status, TwMessageCode.Get, status);
                TwainLog.Write($"     condition: {(TwConditionCode)status.ConditionCode} (status read by the log: {statusCode})");
            }
        }

        private static string Describe(object value, bool result)
        {
            switch (value)
            {
                case TwIdentity id:
                    return string.IsNullOrEmpty(id.ProductName)
                        ? ""
                        : $"\"{id.ProductName}\" (id={id.Id.ToInt64()}, manufacturer=\"{id.Manufacturer}\", family=\"{id.ProductFamily}\", " +
                          $"TWAIN {id.ProtocolMajor}.{id.ProtocolMinor}, driver {id.Version.MajorNum}.{id.Version.MinorNum} \"{id.Version.Info}\", groups=0x{id.SupportedGroups:X})";
                case TwUserInterface ui:
                    return $"ShowUI={ui.ShowUI}, ModalUI={ui.ModalUI}, parent=0x{ui.ParentHand.ToInt64():X}";
                case TwPendingXfers pending:
                    return result ? $"count={pending.Count}, EOJ=0x{pending.EOJ:X}" : "";
                case TwImageInfo info:
                    return result
                        ? $"{info.ImageWidth} x {info.ImageLength} px, {Fix32(info.XResolution)} x {Fix32(info.YResolution)} dpi, {info.BitsPerPixel} bits/pixel, " +
                          $"{info.SamplesPerPixel} sample(s), pixel type={info.PixelType}, planar={info.Planar}, compression={info.Compression}"
                        : "";
                case IntPtr handle:
                    return $"handle=0x{handle.ToInt64():X}";
                default:
                    return "";
            }
        }

        // TW_FIX32: whole part in the low word, fraction in the high word
        private static string Fix32(int value) =>
            ((short)(value & 0xFFFF) + ((value >> 16) & 0xFFFF) / 65536.0).ToString("0.##", CultureInfo.InvariantCulture);

        // ------ DSM entry point DAT_ variants (called through the logging methods above):
        [DllImport("twain_32.dll", EntryPoint = "#1")]
        private static extern TwReturnCode NativeDSMparent([In, Out] TwIdentity origin, IntPtr zeroptr, TwDG dg, TwData data, TwMessageCode messageCode, ref IntPtr refptr);

        [DllImport("twain_32.dll", EntryPoint = "#1")]
        private static extern TwReturnCode NativeDSMident([In, Out] TwIdentity origin, IntPtr zeroptr, TwDG dg, TwData data, TwMessageCode messageCode, [In, Out] TwIdentity idds);

        [DllImport("twain_32.dll", EntryPoint = "#1")]
        private static extern TwReturnCode NativeDSMstatus([In, Out] TwIdentity origin, IntPtr zeroptr, TwDG dg, TwData data, TwMessageCode messageCode, [In, Out] TwStatus dsmstat);

        // ------ DSM entry point DAT_ variants to DS:
        [DllImport("twain_32.dll", EntryPoint = "#1")]
        private static extern TwReturnCode NativeDSuserif([In, Out] TwIdentity origin, [In, Out] TwIdentity dest, TwDG dg, TwData data, TwMessageCode messageCode, TwUserInterface guif);

        [DllImport("twain_32.dll", EntryPoint = "#1")]
        private static extern TwReturnCode NativeDSevent([In, Out] TwIdentity origin, [In, Out] TwIdentity dest, TwDG dg, TwData data, TwMessageCode messageCode, ref TwEvent evt);

        [DllImport("twain_32.dll", EntryPoint = "#1")]
        private static extern TwReturnCode NativeDSstatus([In, Out] TwIdentity origin, [In] TwIdentity dest, TwDG dg, TwData data, TwMessageCode messageCode, [In, Out] TwStatus dsmstat);

        [DllImport("twain_32.dll", EntryPoint = "#1")]
        private static extern TwReturnCode NativeDScap([In, Out] TwIdentity origin, [In] TwIdentity dest, TwDG dg, TwData data, TwMessageCode messageCode, [In, Out] TwCapability capa);

        [DllImport("twain_32.dll", EntryPoint = "#1")]
        private static extern TwReturnCode NativeDSiinf([In, Out] TwIdentity origin, [In] TwIdentity dest, TwDG dg, TwData data, TwMessageCode messageCode, [In, Out] TwImageInfo imginf);

        [DllImport("twain_32.dll", EntryPoint = "#1")]
        private static extern TwReturnCode NativeDSixfer([In, Out] TwIdentity origin, [In] TwIdentity dest, TwDG dg, TwData data, TwMessageCode messageCode, ref IntPtr hbitmap);

        [DllImport("twain_32.dll", EntryPoint = "#1")]
        private static extern TwReturnCode NativeDSpxfer([In, Out] TwIdentity origin, [In] TwIdentity dest, TwDG dg, TwData data, TwMessageCode messageCode, [In, Out] TwPendingXfers pxfr);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        internal static extern IntPtr GlobalAlloc(int flags, int size);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        internal static extern IntPtr GlobalLock(IntPtr handle);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        internal static extern bool GlobalUnlock(IntPtr handle);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        internal static extern IntPtr GlobalFree(IntPtr handle);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern int GetMessagePos();
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern int GetMessageTime();

        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern int GetDeviceCaps(IntPtr hDC, int nIndex);

        [DllImport("gdi32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr CreateDC(string szdriver, string szdevice, string szoutput, IntPtr devmode);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern bool DeleteDC(IntPtr hdc);

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        internal struct WINMSG
        {
            public IntPtr hwnd;
            public int message;
            public IntPtr wParam;
            public IntPtr lParam;
            public int time;
            public int x;
            public int y;
        }
    } // class Twain
}
