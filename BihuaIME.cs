using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("BihuaIME")]
[assembly: AssemblyDescription("Windows 10/11 笔画输入小工具：全局键盘钩子 + 候选窗，支持通配键，不安装、不联网")]
[assembly: AssemblyCompany("作者：Zxianbin")]
[assembly: AssemblyProduct("BihuaIME 笔画输入法")]
[assembly: AssemblyCopyright("Copyright © 2026 Zxianbin")]
[assembly: AssemblyVersion("1.0.2.0")]
[assembly: AssemblyFileVersion("1.0.2.0")]
[assembly: AssemblyInformationalVersion("1.0.2")]

namespace BihuaIME
{
    internal static class NativeMethods
    {
        public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
        public delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        public const int WH_KEYBOARD_LL = 13;
        public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
        public const int WM_KEYDOWN = 0x0100;
        public const int WM_KEYUP = 0x0101;
        public const int WM_SYSKEYDOWN = 0x0104;
        public const int WM_SYSKEYUP = 0x0105;
        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int MA_NOACTIVATE = 3;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct GUITHREADINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hwndActive;
            public IntPtr hwndFocus;
            public IntPtr hwndCapture;
            public IntPtr hwndMenuOwner;
            public IntPtr hwndMoveSize;
            public IntPtr hwndCaret;
            public RECT rcCaret;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public INPUTUNION U;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);

        [DllImport("user32.dll")]
        public static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(ref POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);
    }

    internal sealed class Entry
    {
        public string Char;
        public string Code;
        public double Freq;
        public string Pinyin;
    }

    internal static class Dbg
    {
        private static readonly bool on = Environment.GetEnvironmentVariable("BIHUA_DEBUG") == "1";
        private static readonly ConcurrentQueue<string> queue = new ConcurrentQueue<string>();
        private static readonly object initLock = new object();
        private static Thread writer;

        public static bool On { get { return on; } }

        private static void EnsureWriter()
        {
            if (!on || writer != null) return;
            lock (initLock)
            {
                if (writer != null) return;
                Thread t = new Thread(delegate()
                {
                    string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bihua-debug.log");
                    while (true)
                    {
                        string s;
                        if (queue.TryDequeue(out s))
                        {
                            try { File.AppendAllText(path, s + "\r\n"); }
                            catch { }
                        }
                        else
                        {
                            Thread.Sleep(25);
                        }
                    }
                });
                t.IsBackground = true;
                t.Start();
                writer = t;
            }
        }

        public static void Log(string s)
        {
            if (!on) return;
            EnsureWriter();
            queue.Enqueue(DateTime.Now.ToString("HH:mm:ss.fff") + " " + s);
        }
    }

    internal static class KeyMap
    {
        public static readonly int[] Defaults = { 0x31, 0x32, 0x33, 0x34, 0x35, 0x22 };
        public static readonly int[] Keys = (int[])Defaults.Clone();
        public static readonly string[] StrokeNames = { "横", "竖", "撇", "点", "折", "通配" };
        private static readonly int[][] CandidateKeyVks =
        {
            new int[] { 0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39 },
            new int[] { 0x51, 0x57, 0x45, 0x52, 0x54, 0x59, 0x55, 0x49, 0x4F },
            new int[] { 0x41, 0x53, 0x44, 0x46, 0x47, 0x48, 0x4A, 0x4B, 0x4C }
        };
        private static readonly int[] CandidateNumpadVks =
            { 0x61, 0x62, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69 };
        private static readonly string[] CandidateModeTokens = { "1-9", "q-o", "a-l" };
        private static int candidateMode;

        public static int CandidateMode
        {
            get { return candidateMode; }
        }

        public static string CandidateModeToken
        {
            get { return CandidateModeTokens[candidateMode]; }
        }

        public static string CandidateModeLabel(int mode)
        {
            switch (mode)
            {
                case 0: return "1-9（数字）";
                case 1: return "q-o（Q W E R T Y U I O）";
                case 2: return "a-l（A S D F G H J K L）";
            }
            return "";
        }

        public static string FilePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "keymap.ini"); }
        }

        public static bool IsAllowed(int vk)
        {
            if (vk <= 0 || vk >= 0x100) return false;
            switch (vk)
            {
                case 0x01: // 鼠标左键
                case 0x02: // 鼠标右键
                case 0x04: // 鼠标中键
                case 0x05: // 鼠标侧键 1
                case 0x06: // 鼠标侧键 2
                case 0x10: // Shift
                case 0x11: // Ctrl
                case 0x12: // Alt
                case 0x5B: // Win 左
                case 0x5C: // Win 右
                case 0xA0: // 左 Shift
                case 0xA1: // 右 Shift
                case 0xA2: // 左 Ctrl
                case 0xA3: // 右 Ctrl
                case 0xA4: // 左 Alt
                case 0xA5: // 右 Alt
                case 0xE7: // VK_PACKET（SendInput Unicode 生成的虚拟键）
                    return false;
            }
            return true;
        }

        public static string KeyLabel(int vk)
        {
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
            if (vk >= 0x60 && vk <= 0x69) return "Num" + (vk - 0x60);
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x70 + 1); // F1-F24
            switch (vk)
            {
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0C: return "Clear";
                case 0x0D: return "Enter";
                case 0x13: return "Pause";
                case 0x14: return "CapsLock";
                case 0x1B: return "Esc";
                case 0x20: return "Space";
                case 0x21: return "PgUp";
                case 0x22: return "PgDn";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "←";
                case 0x26: return "↑";
                case 0x27: return "→";
                case 0x28: return "↓";
                case 0x29: return "Select";
                case 0x2A: return "Print";
                case 0x2B: return "Execute";
                case 0x2C: return "PrtSc";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0x2F: return "Help";
                case 0x5D: return "Menu";
                case 0x5F: return "Sleep";
                case 0x6A: return "Num*";
                case 0x6B: return "Num+";
                case 0x6C: return "Num,";
                case 0x6D: return "Num-";
                case 0x6E: return "Num.";
                case 0x6F: return "Num/";
                case 0x90: return "NumLock";
                case 0x91: return "ScrollLock";
                case 0xBA: return ";";
                case 0xBB: return "=";
                case 0xBC: return ",";
                case 0xBD: return "-";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xC0: return "`";
                case 0xDB: return "[";
                case 0xDC: return "\\";
                case 0xDD: return "]";
                case 0xDE: return "'";
                case 0xDF: return "OEM8";
                case 0xA6: return "BrowserBack";
                case 0xA7: return "BrowserFwd";
                case 0xA8: return "BrowserRefresh";
                case 0xA9: return "BrowserStop";
                case 0xAA: return "BrowserSearch";
                case 0xAB: return "BrowserFav";
                case 0xAC: return "BrowserHome";
                case 0xAD: return "VolMute";
                case 0xAE: return "VolDown";
                case 0xAF: return "VolUp";
                case 0xB0: return "MediaNext";
                case 0xB1: return "MediaPrev";
                case 0xB2: return "MediaStop";
                case 0xB3: return "PlayPause";
                case 0xB4: return "Mail";
                case 0xB5: return "MediaSelect";
                case 0xB6: return "App1";
                case 0xB7: return "App2";
                case 0xE2: return "OEM102";
            }
            string name = ((Keys)vk).ToString();
            if (!string.IsNullOrEmpty(name) && name != vk.ToString(CultureInfo.InvariantCulture))
                return name;
            return "VK" + vk.ToString(CultureInfo.InvariantCulture);
        }

        public static string MappingText()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < 6; i++)
            {
                if (i > 0) sb.Append("  ");
                sb.Append(KeyLabel(Keys[i])).Append('=').Append(StrokeNames[i]);
            }
            return sb.ToString();
        }

        public static int StrokeForVk(int vk)
        {
            for (int i = 0; i < 6; i++)
                if (Keys[i] == vk) return i + 1;
            return 0;
        }

        // 当前候选键方案下，vk 对应的候选位置（从 0 开始）；不是候选键返回 -1。
        public static int CandidateIndexForVk(int vk)
        {
            int[] keys = CandidateKeyVks[candidateMode];
            for (int i = 0; i < keys.Length; i++)
                if (keys[i] == vk) return i;
            if (candidateMode == 0)
            {
                for (int i = 0; i < CandidateNumpadVks.Length; i++)
                    if (CandidateNumpadVks[i] == vk) return i;
            }
            return -1;
        }

        public static string CandidateKeyLabel(int index)
        {
            if (index < 0 || index >= 9) return "";
            return KeyLabel(CandidateKeyVks[candidateMode][index]);
        }

        // 当前候选键里已被设成笔画/通配键的那些（映射优先，会在选字之前当笔画）。
        public static string CandidateConflictText()
        {
            StringBuilder sb = new StringBuilder();
            int[] keys = CandidateKeyVks[candidateMode];
            for (int i = 0; i < keys.Length; i++)
                AppendCandidateConflict(sb, keys[i]);
            if (candidateMode == 0)
            {
                for (int i = 0; i < CandidateNumpadVks.Length; i++)
                    AppendCandidateConflict(sb, CandidateNumpadVks[i]);
            }
            return sb.ToString();
        }

        private static void AppendCandidateConflict(StringBuilder sb, int vk)
        {
            for (int i = 0; i < 6; i++)
            {
                if (Keys[i] != vk) continue;
                if (sb.Length > 0) sb.Append('、');
                sb.Append(KeyLabel(vk)).Append("（").Append(StrokeNames[i]).Append("）");
                return;
            }
        }

        public static bool IsValid(int[] keys)
        {
            if (keys == null || keys.Length != 6) return false;
            for (int i = 0; i < 6; i++)
            {
                if (!IsAllowed(keys[i])) return false;
                for (int j = 0; j < i; j++)
                    if (keys[i] == keys[j]) return false;
            }
            return true;
        }

        public static void Load()
        {
            int loadedMode = 0;
            try
            {
                if (!File.Exists(FilePath))
                {
                    candidateMode = 0;
                    return;
                }
                int[] loaded = (int[])Defaults.Clone();
                string[] lines = File.ReadAllLines(FilePath, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string s = lines[i].Trim();
                    if (s.Length == 0 || s.StartsWith("#")) continue;
                    int eq = s.IndexOf('=');
                    if (eq < 0) continue;
                    string name = s.Substring(0, eq).Trim().ToLowerInvariant();
                    string val = s.Substring(eq + 1).Trim();
                    if (name == "candidatekeys")
                    {
                        int mode = ParseCandidateMode(val);
                        if (mode >= 0) loadedMode = mode;
                        else Dbg.Log("KeyMap unknown candidatekeys=" + val);
                        continue;
                    }
                    int idx = -1;
                    if (name == "stroke1") idx = 0;
                    else if (name == "stroke2") idx = 1;
                    else if (name == "stroke3") idx = 2;
                    else if (name == "stroke4") idx = 3;
                    else if (name == "stroke5") idx = 4;
                    else if (name == "stroke6") idx = 5;
                    if (idx < 0) continue;
                    int code;
                    if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out code) && IsAllowed(code))
                        loaded[idx] = code;
                }
                candidateMode = loadedMode;
                if (IsValid(loaded))
                    Array.Copy(loaded, Keys, 6);
                else
                {
                    Array.Copy(Defaults, Keys, 6);
                    Dbg.Log("KeyMap invalid, defaults used");
                }
            }
            catch (Exception ex)
            {
                candidateMode = 0;
                Array.Copy(Defaults, Keys, 6);
                Dbg.Log("KeyMap.Load ERROR " + ex);
            }
        }

        private static int ParseCandidateMode(string val)
        {
            switch ((val ?? "").Trim().ToLowerInvariant())
            {
                case "1-9": return 0;
                case "q-o": return 1;
                case "a-l": return 2;
            }
            return -1;
        }

        public static bool TryApply(int[] newKeys, out string error)
        {
            error = "";
            if (!IsValid(newKeys))
            {
                error = "笔画键和通配键不能重复，且不能是 Ctrl/Alt/Shift/Win 这些纯修饰键或鼠标键。";
                return false;
            }
            if (!WriteConfig(newKeys, candidateMode, out error)) return false;
            Array.Copy(newKeys, Keys, 6);
            return true;
        }

        public static bool TrySetCandidateMode(int mode, out string error)
        {
            error = "";
            if (mode < 0 || mode >= CandidateModeTokens.Length)
            {
                error = "未知的候选键方案。";
                return false;
            }
            if (mode == candidateMode) return true;
            if (!WriteConfig(Keys, mode, out error)) return false;
            candidateMode = mode;
            return true;
        }

        private static bool WriteConfig(int[] keys, int mode, out string error)
        {
            error = "";
            if (mode < 0 || mode >= CandidateModeTokens.Length)
            {
                error = "未知的候选键方案。";
                return false;
            }
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# BihuaIME 按键映射（Windows 虚拟键码）。默认：1 横、2 竖、3 撇、4 点、5 折、PgDn 通配。");
                sb.AppendLine("# 也可以在托盘菜单「按键设置…」里修改。");
                sb.AppendLine("# stroke1..stroke5 分别对应 横 竖 撇 点 折；stroke6 是通配（匹配任意一笔）；等号右边是虚拟键码。");
                for (int i = 0; i < 6; i++)
                    sb.AppendLine("stroke" + (i + 1).ToString(CultureInfo.InvariantCulture) + "=" +
                        keys[i].ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("# 候选键方案；1-9=数字（主键盘和小键盘），q-o=Q W E R T Y U I O，a-l=A S D F G H J K L。");
                sb.AppendLine("candidatekeys=" + CandidateModeTokens[mode]);
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
                return true;
            }
            catch (Exception ex)
            {
                error = "保存设置失败：" + ex.Message;
                return false;
            }
        }

        public static bool IsImeFunctionKey(int vk)
        {
            if (CandidateIndexForVk(vk) >= 0) return true;
            switch (vk)
            {
                case 0x08: // Backspace
                case 0x09: // Tab
                case 0x0D: // Enter
                case 0x1B: // Esc
                case 0x20: // Space
                case 0x21: // PageUp
                case 0x22: // PageDown
                case 0x25: // Left
                case 0x26: // Up
                case 0x27: // Right
                case 0x28: // Down
                case 0xBD: // -
                case 0xBB: // =
                case 0xDB: // [
                case 0xDD: // ]
                    return true;
            }
            return false;
        }

        public static string HintText()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("笔画输入已开启 ｜ ");
            for (int i = 0; i < 6; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(KeyLabel(Keys[i])).Append(StrokeNames[i]);
            }
            sb.Append(" ｜ 点托盘图标切回系统输入");
            return sb.ToString();
        }
    }

    internal static class ZiKu
    {
        public static readonly List<Entry> All = new List<Entry>();
        private static bool loaded;

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            Assembly asm = Assembly.GetExecutingAssembly();
            Stream s = asm.GetManifestResourceStream("bihua-data.txt");
            if (s == null) throw new InvalidOperationException("字库资源缺失");
            using (s)
            using (StreamReader r = new StreamReader(s, Encoding.UTF8))
            {
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    if (line.Length == 0) continue;
                    string[] p = line.Split('\t');
                    if (p.Length < 3) continue;
                    double f;
                    double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out f);
                    Entry e = new Entry();
                    e.Char = p[0];
                    e.Code = p[1];
                    e.Freq = f;
                    e.Pinyin = p.Length > 3 ? p[3] : "";
                    All.Add(e);
                }
            }
            All.Sort(delegate(Entry a, Entry b)
            {
                int c = b.Freq.CompareTo(a.Freq);
                if (c != 0) return c;
                return string.CompareOrdinal(a.Char, b.Char);
            });
        }

        // 编码里没有 ? 时：精确匹配排前 + 以该编码开头的字（沿用原逻辑），各按字频降序。
        // 编码里有 ? 时（通配）：只匹配长度相同、? 处任意、其余位置相同的编码。
        public static List<Entry> Search(string code, out int total)
        {
            bool wild = code.IndexOf('?') >= 0;
            List<Entry> exact = new List<Entry>();
            List<Entry> prefix = new List<Entry>();
            for (int i = 0; i < All.Count; i++)
            {
                Entry e = All[i];
                if (wild)
                {
                    if (Matches(e.Code, code)) exact.Add(e);
                    continue;
                }
                if (e.Code.StartsWith(code, StringComparison.Ordinal))
                {
                    if (e.Code.Length == code.Length) exact.Add(e);
                    else prefix.Add(e);
                }
            }
            if (!wild) exact.AddRange(prefix);
            total = exact.Count;
            return exact;
        }

        private static bool Matches(string value, string pattern)
        {
            if (value == null || pattern == null) return false;
            if (value.Length != pattern.Length) return false;
            for (int i = 0; i < pattern.Length; i++)
            {
                if (pattern[i] == '?') continue;
                if (value[i] != pattern[i]) return false;
            }
            return true;
        }
    }

    internal sealed class CandidateWindow : Form
    {
        public const int PageSize = 9;

        private readonly ImeContext owner;
        private readonly float scale;
        private readonly Font charFont;
        private readonly Font pyFont;
        private readonly Font headerFont;
        private readonly Font numberFont;
        private readonly StringFormat centerFmt;
        private readonly StringFormat headerFmt;
        private readonly int pad;
        private readonly int headerH;
        private readonly int cellW;
        private readonly int cellH;
        private readonly SolidBrush inkBrush;
        private readonly SolidBrush grayBrush;
        private readonly SolidBrush hiBrush;
        private readonly SolidBrush numberBrush;
        private readonly Pen hiPen;
        private readonly Size fullSize;

        private string code = "";
        private List<Entry> candidates = new List<Entry>();
        private int page;
        private int hi;
        private int total;
        private bool hintMode;
        private string hintText = "";

        public CandidateWindow(ImeContext owner)
        {
            this.owner = owner;

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                scale = g.DpiX / 96f;
            }

            charFont = new Font("Microsoft YaHei UI", 18f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            pyFont = new Font("Microsoft YaHei UI", 9.5f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            headerFont = new Font("Microsoft YaHei UI", 11f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            numberFont = new Font("Microsoft YaHei UI", 10f * scale, FontStyle.Bold, GraphicsUnit.Pixel);

            pad = Math.Max(4, (int)Math.Round(8 * scale));
            headerH = headerFont.Height + (int)Math.Round(8 * scale);
            cellW = (int)Math.Round(56 * scale);
            cellH = (int)Math.Round(50 * scale);

            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.StartPosition = FormStartPosition.Manual;
            this.AutoScaleMode = AutoScaleMode.None;
            this.BackColor = Color.FromArgb(252, 252, 253);
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);

            this.ClientSize = new Size(pad * 2 + PageSize * cellW, pad * 2 + headerH + cellH);
            fullSize = this.ClientSize;

            centerFmt = new StringFormat();
            centerFmt.Alignment = StringAlignment.Center;
            centerFmt.LineAlignment = StringAlignment.Center;
            centerFmt.FormatFlags = StringFormatFlags.NoWrap;

            headerFmt = new StringFormat();
            headerFmt.Alignment = StringAlignment.Near;
            headerFmt.LineAlignment = StringAlignment.Center;
            headerFmt.FormatFlags = StringFormatFlags.NoWrap;
            headerFmt.Trimming = StringTrimming.EllipsisCharacter;

            inkBrush = new SolidBrush(Color.FromArgb(28, 30, 34));
            grayBrush = new SolidBrush(Color.FromArgb(108, 118, 132));
            hiBrush = new SolidBrush(Color.FromArgb(214, 232, 255));
            numberBrush = new SolidBrush(Color.FromArgb(80, 112, 162));
            hiPen = new Pen(Color.FromArgb(100, 150, 230), Math.Max(1f, scale));
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // 注意：这个进程里给隐藏窗体加 WS_EX_NOACTIVATE 会导致整个进程的键盘输入消失
                // （连低级钩子都收不到），所以不用它；不抢焦点靠 ShowWithoutActivation + WM_MOUSEACTIVATE。
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)NativeMethods.MA_NOACTIVATE;
                return;
            }
            // 提示条只是提示，不要挡住下面的窗口/托盘图标。
            if (m.Msg == 0x0084 && hintMode)
            {
                m.Result = (IntPtr)(-1); // HTTRANSPARENT
                return;
            }
            base.WndProc(ref m);
        }

        private Rectangle CellRect(int i)
        {
            return new Rectangle(pad + i * cellW, pad + headerH, cellW, cellH);
        }

        private static readonly string[] StrokeNamesForDigits =
        {
            "", "横", "竖", "撇", "点", "折"
        };

        private static string CodeNames(string code)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < code.Length; i++)
            {
                char c = code[i];
                if (c == '?') sb.Append("通配");
                else if (c >= '1' && c <= '5') sb.Append(StrokeNamesForDigits[c - '0']);
            }
            return sb.ToString();
        }

        public void ShowHint(Point anchor, string text)
        {
            hintMode = true;
            hintText = text;
            code = "";
            candidates = new List<Entry>();
            total = 0;
            page = 0;
            hi = 0;
            int w = TextRenderer.MeasureText(text, headerFont).Width + pad * 2;
            Rectangle wa = Screen.FromPoint(anchor).WorkingArea;
            int maxW = Math.Max((int)(260 * scale), wa.Width - pad * 4);
            if (w > maxW) w = maxW;
            if (w < (int)(260 * scale)) w = (int)(260 * scale);
            ClientSize = new Size(w, pad * 2 + headerH);
            Point target = ComputeLocation(anchor);
            Dbg.Log("ShowHint target=" + target.X + "," + target.Y + " size=" + Width + "x" + Height + " anchor=" + anchor.X + "," + anchor.Y);
            if (!Visible)
            {
                Location = target;
                Show();
            }
            else if (Location != target)
            {
                Location = target;
            }
            Invalidate();
        }

        public void ShowCandidates(string newCode, List<Entry> cands, int curPage, int curHi, int totalCount, Point anchor)
        {
            code = newCode;
            candidates = cands;
            page = curPage;
            hi = curHi;
            total = totalCount;
            hintMode = false;
            if (ClientSize != fullSize) ClientSize = fullSize;
            Dbg.Log("ShowCandidates code=" + code + " cand=" + candidates.Count + " wasVisible=" + Visible);

            if (code.Length == 0)
            {
                if (Visible) Hide();
                return;
            }

            bool wasVisible = Visible;
            Point target = ComputeLocation(anchor);
            if (!wasVisible)
            {
                Location = target;
                Show();
            }
            else if (Location != target)
            {
                Location = target;
            }
            Invalidate();
        }

        public void HideWindow()
        {
            if (Visible) Hide();
        }

        private Point ComputeLocation(Point anchor)
        {
            Rectangle wa = Screen.FromPoint(anchor).WorkingArea;
            int margin = (int)Math.Round(8 * scale);
            int x = anchor.X;
            int y = anchor.Y + margin;
            if (y + Height > wa.Bottom - margin)
            {
                y = anchor.Y - Height - (int)Math.Round(24 * scale);
                if (y < wa.Top + margin) y = wa.Bottom - margin - Height;
            }
            if (y < wa.Top) y = wa.Top;
            if (y + Height > wa.Bottom) y = Math.Max(wa.Top, wa.Bottom - Height);
            if (x + Width > wa.Right) x = wa.Right - Width;
            if (x < wa.Left) x = wa.Left;
            return new Point(x, y);
        }

        private static GraphicsPath RoundRect(Rectangle r, float radius)
        {
            float d = radius * 2f;
            if (d <= 0.5f) d = 1f;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Dbg.Log("paint start code=" + code + " cand=" + candidates.Count + " size=" + ClientSize);
            try { PaintCore(e); Dbg.Log("paint done"); }
            catch (Exception ex) { Dbg.Log("paint ERROR " + ex); }
        }

        private void PaintCore(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(this.BackColor);

            using (Pen border = new Pen(Color.FromArgb(150, 160, 175), Math.Max(1f, scale)))
            {
                g.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }

            if (hintMode)
            {
                RectangleF hr = new RectangleF(pad, pad, ClientSize.Width - pad * 2, ClientSize.Height - pad * 2);
                g.DrawString(hintText, headerFont, inkBrush, hr, centerFmt);
                return;
            }

            string header;
            if (candidates.Count == 0)
            {
                header = "笔画 " + code + " ｜ " + CodeNames(code) + " ｜ 没有匹配的字";
            }
            else
            {
                int pages = (candidates.Count + PageSize - 1) / PageSize;
                header = "笔画 " + code + " ｜ " + CodeNames(code) + " ｜ 第 " + (page + 1) + "/" + pages + " 页 ｜ 共 " + total + " 字";
            }

            Rectangle headerRect = new Rectangle(pad, pad, ClientSize.Width - pad * 2, headerH);
            g.DrawString(header, headerFont, grayBrush, headerRect, headerFmt);

            int start = page * PageSize;
            for (int i = 0; i < PageSize; i++)
            {
                int idx = start + i;
                if (idx >= candidates.Count) break;
                Entry en = candidates[idx];
                Rectangle r = CellRect(i);

                if (i == hi)
                {
                    using (GraphicsPath gp = RoundRect(r, 6f * scale))
                    {
                        g.FillPath(hiBrush, gp);
                        g.DrawPath(hiPen, gp);
                    }
                }

                float pyH = pyFont.Height + 2f * scale;
                RectangleF pyRect = new RectangleF(r.X, r.Y + 1f * scale, r.Width, pyH);
                g.DrawString(en.Pinyin, pyFont, grayBrush, pyRect, centerFmt);

                RectangleF numberRect = new RectangleF(
                    r.X + 3f * scale, r.Y + 1f * scale, 16f * scale, pyH);
                g.DrawString(KeyMap.CandidateKeyLabel(i), numberFont,
                    numberBrush, numberRect, headerFmt);

                RectangleF chRect = new RectangleF(r.X, r.Y + pyH, r.Width, r.Height - pyH);
                g.DrawString(en.Char, charFont, inkBrush, chRect, centerFmt);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Dbg.Log("cand MouseDown hint=" + hintMode + " loc=" + e.Location + " code=" + code + " cand=" + candidates.Count);
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < PageSize; i++)
            {
                if (CellRect(i).Contains(e.Location))
                {
                    int idx = page * PageSize + i;
                    if (idx < candidates.Count) owner.PickIndex(idx);
                    return;
                }
            }
        }

    }

    internal sealed class SettingsForm : Form
    {
        private readonly float scale;
        private readonly int[] temp;
        private readonly Button[] keyButtons = new Button[6];
        private readonly Label statusLabel;
        private readonly Font titleFont;
        private readonly Font uiFont;
        private readonly Font smallFont;
        private int captureIndex = -1;
        private const string IdleNote = "开启后一直保持，关闭请点托盘『笔』图标；其他按键照常输入。若把选字键（当前候选键）/翻页/删除/取消键设为笔画或通配键，它会优先当笔画。";

        public SettingsForm()
        {
            temp = (int[])KeyMap.Keys.Clone();
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                scale = g.DpiX / 96f;

            titleFont = new Font("Microsoft YaHei UI", 20f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
            uiFont = new Font("Microsoft YaHei UI", 14f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            smallFont = new Font("Microsoft YaHei UI", 11.5f * scale, FontStyle.Regular, GraphicsUnit.Pixel);

            this.Text = "笔画输入法 · 按键设置";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.AutoScaleMode = AutoScaleMode.None;
            this.BackColor = Color.FromArgb(252, 252, 253);
            this.Font = uiFont;
            this.ShowIcon = false;
            int W = (int)(520 * scale);
            int H = (int)(596 * scale);
            this.ClientSize = new Size(W, H);

            int pad = (int)(22 * scale);
            Label title = new Label();
            title.Text = "笔画按键设置";
            title.Font = titleFont;
            title.AutoSize = true;
            title.Location = new Point(pad, (int)(14 * scale));
            this.Controls.Add(title);

            Label tip = new Label();
            tip.Text = "默认：1横 2竖 3撇 4点 5折 PgDn通配。点击右侧按钮后按新键；除 Ctrl/Alt/Shift/Win 这些纯修饰键外，键盘按键都能设（包括 Insert、Home、PgUp、Delete、End、PgDn、Backspace、Enter、F1-F24、小键盘等）。";
            tip.Font = smallFont;
            tip.ForeColor = Color.FromArgb(90, 98, 110);
            tip.Location = new Point(pad, (int)(50 * scale));
            tip.Size = new Size(W - pad * 2, (int)(76 * scale));
            this.Controls.Add(tip);

            int rowTop = (int)(136 * scale);
            int rowH = (int)(48 * scale);
            for (int i = 0; i < 6; i++)
            {
                int y = rowTop + i * rowH;
                Label lab = new Label();
                lab.Text = KeyMap.StrokeNames[i];
                lab.Font = uiFont;
                lab.TextAlign = ContentAlignment.MiddleLeft;
                lab.Location = new Point(pad, y);
                lab.Size = new Size((int)(52 * scale), (int)(36 * scale));
                this.Controls.Add(lab);

                Button b = new Button();
                b.Font = uiFont;
                b.TextAlign = ContentAlignment.MiddleCenter;
                b.Location = new Point(pad + (int)(64 * scale), y);
                b.Size = new Size(W - pad * 2 - (int)(64 * scale), (int)(36 * scale));
                int index = i;
                b.Click += delegate
                {
                    if (captureIndex == index) CancelCapture();
                    else BeginCapture(index);
                };
                this.Controls.Add(b);
                keyButtons[i] = b;
            }

            statusLabel = new Label();
            statusLabel.Font = smallFont;
            statusLabel.ForeColor = Color.FromArgb(90, 98, 110);
            statusLabel.Location = new Point(pad, rowTop + 6 * rowH + (int)(6 * scale));
            statusLabel.Size = new Size(W - pad * 2, (int)(56 * scale));
            statusLabel.Text = IdleNote;
            this.Controls.Add(statusLabel);

            int btnY = H - (int)(66 * scale);
            Button reset = new Button();
            reset.Text = "恢复默认";
            reset.Font = uiFont;
            reset.Location = new Point(pad, btnY);
            reset.Size = new Size((int)(126 * scale), (int)(38 * scale));
            reset.Click += delegate { ResetDefaults(); };
            this.Controls.Add(reset);

            int bw = (int)(96 * scale);
            int gap = (int)(10 * scale);
            Button ok = new Button();
            ok.Text = "确定";
            ok.Font = uiFont;
            ok.Location = new Point(W - pad - bw * 2 - gap, btnY);
            ok.Size = new Size(bw, (int)(38 * scale));
            ok.Click += delegate { Confirm(); };
            this.Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.Font = uiFont;
            cancel.Location = new Point(W - pad - bw, btnY);
            cancel.Size = new Size(bw, (int)(38 * scale));
            cancel.Click += delegate { this.DialogResult = DialogResult.Cancel; this.Close(); };
            this.Controls.Add(cancel);

            RefreshButtons();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                if (titleFont != null) titleFont.Dispose();
                if (uiFont != null) uiFont.Dispose();
                if (smallFont != null) smallFont.Dispose();
            }
        }

        private void RefreshButtons()
        {
            for (int i = 0; i < 6; i++)
            {
                if (keyButtons[i] == null) continue;
                keyButtons[i].Text = (i == captureIndex)
                    ? "请按一个键…（再点取消）"
                    : KeyMap.KeyLabel(temp[i]);
            }
        }

        private void BeginCapture(int index)
        {
            captureIndex = index;
            statusLabel.ForeColor = Color.FromArgb(90, 98, 110);
            statusLabel.Text = "正在设置「" + KeyMap.StrokeNames[index] + "」：请按一个键；再点一次本行按钮取消。";
            RefreshButtons();
            keyButtons[index].Focus();
        }

        private void SyncButtons()
        {
            captureIndex = -1;
            RefreshButtons();
        }

        private void CancelCapture()
        {
            SyncButtons();
            statusLabel.ForeColor = Color.FromArgb(90, 98, 110);
            statusLabel.Text = IdleNote;
        }

        private void ResetDefaults()
        {
            Array.Copy(KeyMap.Defaults, temp, 6);
            SyncButtons();
            statusLabel.ForeColor = Color.FromArgb(90, 98, 110);
            statusLabel.Text = "已恢复默认（1 横 2 竖 3 撇 4 点 5 折 PgDn 通配），点「确定」保存。";
        }

        private void Confirm()
        {
            SyncButtons();
            string err;
            if (!KeyMap.TryApply(temp, out err))
            {
                statusLabel.ForeColor = Color.FromArgb(190, 60, 60);
                statusLabel.Text = err;
                return;
            }
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private static bool IsModifierVk(int vk)
        {
            return vk == 0x10 || vk == 0x11 || vk == 0x12 || vk == 0x5B || vk == 0x5C
                || vk == 0xA0 || vk == 0xA1 || vk == 0xA2 || vk == 0xA3 || vk == 0xA4 || vk == 0xA5;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (captureIndex >= 0)
            {
                int vk = (int)(keyData & Keys.KeyCode);
                if (IsModifierVk(vk))
                    return true;
                if ((keyData & Keys.Control) == Keys.Control || (keyData & Keys.Alt) == Keys.Alt)
                {
                    statusLabel.ForeColor = Color.FromArgb(190, 60, 60);
                    statusLabel.Text = "请直接按目标键，不要加 Ctrl/Alt。";
                    return true;
                }
                if (!KeyMap.IsAllowed(vk))
                {
                    statusLabel.ForeColor = Color.FromArgb(190, 60, 60);
                    statusLabel.Text = "这个键不能用作笔画键（Ctrl/Alt/Shift/Win 这些纯修饰键和鼠标键不行）。";
                    return true;
                }
                for (int i = 0; i < 6; i++)
                {
                    if (i != captureIndex && temp[i] == vk)
                    {
                        statusLabel.ForeColor = Color.FromArgb(190, 60, 60);
                        statusLabel.Text = "这个键已经分配给「" + KeyMap.StrokeNames[i] + "」了，换一个。";
                        return true;
                    }
                }
                int idx = captureIndex;
                temp[idx] = vk;
                SyncButtons();
                statusLabel.ForeColor = Color.FromArgb(90, 98, 110);
                string statusText = KeyMap.StrokeNames[idx] + " 已设为「" + KeyMap.KeyLabel(vk) + "」，点「确定」保存。";
                if (KeyMap.IsImeFunctionKey(vk))
                    statusText += " 注意：它也是输入法功能键，会优先当笔画。";
                statusLabel.Text = statusText;
                return true;
            }
            if ((keyData & Keys.KeyCode) == Keys.Escape)
            {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    internal sealed class ImeContext : ApplicationContext
    {
        private const int PageSize = CandidateWindow.PageSize;

        private readonly CandidateWindow window;
        private readonly NotifyIcon tray;
        private Icon trayIconOn;
        private Icon trayIconOff;
        private bool trayIconShowsActive;
        private bool trayLeftHandled;
        private readonly ContextMenuStrip menu;
        private readonly ToolStripMenuItem strokeItem;
        private readonly ToolStripMenuItem systemItem;
        private readonly ToolStripMenuItem startupItem;
        private readonly ToolStripMenuItem[] candidateModeItems = new ToolStripMenuItem[3];
        private static NativeMethods.LowLevelKeyboardProc hookProc;
        private static NativeMethods.WinEventDelegate winEventProc;
        private static bool injecting;
        private IntPtr winEventHook = IntPtr.Zero;
        private System.Windows.Forms.Timer rearmTimer;
        private int selfPid;
        private readonly HashSet<int> downKeys = new HashSet<int>();
        private readonly HashSet<int> swallowUp = new HashSet<int>();
        private IntPtr hook = IntPtr.Zero;
        private bool active;
        private string code = "";
        private List<Entry> candidates = new List<Entry>();
        private int total;
        private int page;
        private int hi;
        private bool uiScheduled;
        private bool cleanedUp;
        private bool hintActive;
        private bool needRefresh;
        private readonly System.Windows.Forms.Timer hintTimer;
        private bool paused;
        private bool settingsOpen;
        private readonly EventWaitHandle toggleEvent;
        private Thread toggleThread;
        private System.Windows.Forms.Timer trayPromoteTimer;
        private int trayPromoteTries;

        public ImeContext()
        {
            Dbg.Log("ctor start");
            ZiKu.Load();
            Dbg.Log("ziku loaded " + ZiKu.All.Count);

            window = new CandidateWindow(this);
            Dbg.Log("window created");
            IntPtr dummyHandle = window.Handle; // 强制创建句柄，BeginInvoke 在窗口未显示时也可用
            Dbg.Log("window handle=" + dummyHandle.ToInt64());

            toggleEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\BihuaIME.Toggle");
            toggleThread = new Thread(ToggleWaitLoop);
            toggleThread.IsBackground = true;
            toggleThread.Start();

            Dbg.Log("before tray");
            tray = new NotifyIcon();
            try
            {
                Icon ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (ic == null) ic = SystemIcons.Application;
                trayIconOn = ic;
                trayIconOff = MakeGrayIcon(ic) ?? ic;
                tray.Icon = trayIconOff;
                trayIconShowsActive = false;
            }
            catch
            {
                tray.Icon = SystemIcons.Application;
            }
            tray.Text = "笔画输入法 · 系统输入（点击开启笔画输入）";
            Dbg.Log("tray icon set");

            menu = new ContextMenuStrip();
            strokeItem = new ToolStripMenuItem("笔画输入");
            strokeItem.Click += delegate { SetMode(true); };
            menu.Items.Add(strokeItem);
            systemItem = new ToolStripMenuItem("系统输入");
            systemItem.Click += delegate { SetMode(false); };
            menu.Items.Add(systemItem);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem settingsItem = new ToolStripMenuItem("按键设置…");
            settingsItem.Click += delegate { OpenSettings(); };
            menu.Items.Add(settingsItem);

            ToolStripMenuItem candidateItem = new ToolStripMenuItem("候选键设置");
            for (int i = 0; i < candidateModeItems.Length; i++)
            {
                int mode = i;
                ToolStripMenuItem modeItem = new ToolStripMenuItem(KeyMap.CandidateModeLabel(mode));
                modeItem.Click += delegate { SetCandidateMode(mode); };
                candidateModeItems[i] = modeItem;
                candidateItem.DropDownItems.Add(modeItem);
            }
            menu.Items.Add(candidateItem);

            startupItem = new ToolStripMenuItem("开机自动启动");
            startupItem.CheckOnClick = true;
            startupItem.Checked = IsStartupEnabled();
            startupItem.Click += delegate
            {
                try
                {
                    SetStartup(startupItem.Checked);
                }
                catch (Exception ex)
                {
                    startupItem.Checked = !startupItem.Checked;
                    MessageBox.Show("设置开机启动失败：" + ex.Message, "笔画输入法");
                }
            };
            menu.Items.Add(startupItem);

            ToolStripMenuItem helpItem = new ToolStripMenuItem("使用说明");
            helpItem.Click += delegate { OpenHelp(); };
            menu.Items.Add(helpItem);

            ToolStripMenuItem aboutItem = new ToolStripMenuItem("关于");
            aboutItem.Click += delegate
            {
                string ver = Application.ProductVersion;
                MessageBox.Show(
                    "BihuaIME 笔画输入法  " + ver + "\n\n" +
                    "Windows 10/11 笔画输入小工具：全局键盘钩子 + 候选窗。\n" +
                    "不安装、不联网、不记录输入。\n\n" +
                    "字库：cnchar-order（笔顺）+ SUBTLEX-CH（字频）\n" +
                    "作者：Zxianbin",
                    "关于 BihuaIME", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            menu.Items.Add(aboutItem);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += delegate { ExitApp(); };
            menu.Items.Add(exitItem);
            menu.Opening += delegate { SyncMenu(); };

            Dbg.Log("menu built");
            tray.ContextMenuStrip = menu;
            tray.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                Dbg.Log("tray MouseDown " + e.Button);
                if (e.Button == MouseButtons.Left)
                {
                    trayLeftHandled = true;
                    ToggleMode();
                }
            };
            tray.MouseUp += delegate(object sender, MouseEventArgs e)
            {
                Dbg.Log("tray MouseUp " + e.Button);
            };
            tray.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                Dbg.Log("tray MouseClick " + e.Button);
                if (e.Button == MouseButtons.Left && !trayLeftHandled) ToggleMode();
                trayLeftHandled = false;
            };
            tray.MouseDoubleClick += delegate(object sender, MouseEventArgs e)
            {
                Dbg.Log("tray MouseDoubleClick " + e.Button);
            };
            Dbg.Log("before tray visible");
            tray.Visible = true;
            Dbg.Log("tray visible done");

            hookProc = new NativeMethods.LowLevelKeyboardProc(KeyboardProc);
            hook = NativeMethods.SetWindowsHookEx(
                NativeMethods.WH_KEYBOARD_LL,
                hookProc,
                NativeMethods.GetModuleHandle(null),
                0);
            Dbg.Log("hook=" + hook.ToInt64() + " err=" + Marshal.GetLastWin32Error());

            selfPid = System.Diagnostics.Process.GetCurrentProcess().Id;
            if (hook != IntPtr.Zero)
            {
                // Some foreground apps (Chromium/Electron/WebView2/Tauri 2 windows that install
                // their own WH_KEYBOARD_LL hook) make Windows stop calling low-level hooks.
                // Re-installing the hook when another app comes to the front re-arms delivery.
                winEventProc = new NativeMethods.WinEventDelegate(OnForegroundChanged);
                winEventHook = NativeMethods.SetWinEventHook(
                    NativeMethods.EVENT_SYSTEM_FOREGROUND,
                    NativeMethods.EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero,
                    winEventProc,
                    0,
                    0,
                    NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);
                Dbg.Log("winEventHook=" + winEventHook.ToInt64() + " err=" + Marshal.GetLastWin32Error());

                rearmTimer = new System.Windows.Forms.Timer();
                rearmTimer.Interval = 1000;
                rearmTimer.Tick += delegate
                {
                    // Windows can silently stop calling low-level hooks while some
                    // Chromium/WebView2 apps are in front. Keep a fresh hook while
                    // we are enabled and another app is in the foreground.
                    if (active && !paused && !IsOwnProcessForeground()) SwapKeyboardHook();
                };
                rearmTimer.Start();
            }

            Application.ApplicationExit += delegate { Cleanup(); };

            if (hook == IntPtr.Zero)
            {
                MessageBox.Show("无法安装全局键盘钩子，笔画输入法不能工作。", "笔画输入法");
            }
            hintTimer = new System.Windows.Forms.Timer();
            hintTimer.Interval = 4000;
            hintTimer.Tick += delegate
            {
                hintTimer.Stop();
                hintActive = false;
                ScheduleUi();
            };
            Dbg.Log("ctor done");
            StartTrayPromotion();
        }

        private void SyncMenu()
        {
            if (strokeItem != null) strokeItem.Checked = active;
            if (systemItem != null) systemItem.Checked = !active;
            if (startupItem != null) startupItem.Checked = IsStartupEnabled();
            for (int i = 0; i < candidateModeItems.Length; i++)
            {
                if (candidateModeItems[i] != null)
                    candidateModeItems[i].Checked = (KeyMap.CandidateMode == i);
            }
        }

        private void SetCandidateMode(int mode)
        {
            if (KeyMap.CandidateMode == mode) return;
            string error;
            if (!KeyMap.TrySetCandidateMode(mode, out error))
            {
                MessageBox.Show("保存候选键设置失败：" + error, "笔画输入法");
                SyncMenu();
                return;
            }
            SyncMenu();
            ScheduleUi();

            string conflicts = KeyMap.CandidateConflictText();
            if (conflicts.Length > 0)
            {
                MessageBox.Show(
                    "候选键已切换为「" + KeyMap.CandidateModeLabel(mode) + "」，并保存到 keymap.ini。\n\n" +
                    "但这些键现在是笔画/通配键，仍会优先当笔画，不能用来选字：\n" + conflicts + "\n\n" +
                    "可以在「按键设置…」里更换这些笔画键。",
                    "候选键设置", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void UpdateTrayText()
        {
            string s;
            if (active)
            {
                s = code.Length > 0
                    ? ("笔画 " + code + " · " + total + " 字（点击切回系统输入）")
                    : "笔画输入法 · 已开启（点击切回系统输入）";
            }
            else
            {
                s = "笔画输入法 · 系统输入（点击开启笔画输入）";
            }
            tray.Text = s;
            if ((active ? trayIconOn : trayIconOff) != null)
            {
                if (active != trayIconShowsActive)
                {
                    tray.Icon = active ? trayIconOn : trayIconOff;
                    trayIconShowsActive = active;
                    Dbg.Log("tray icon " + (active ? "on" : "off"));
                }
            }
            SyncMenu();
        }

        private void StartTrayPromotion()
        {
            bool found, changed;
            TryPromoteTrayIcon(out found, out changed);
            Dbg.Log("tray promote start found=" + found + " changed=" + changed);
            if (changed)
            {
                RefreshTrayIcon();
                return;
            }
            if (found) return;

            trayPromoteTries = 0;
            trayPromoteTimer = new System.Windows.Forms.Timer();
            trayPromoteTimer.Interval = 800;
            trayPromoteTimer.Tick += delegate
            {
                trayPromoteTries++;
                bool f, c;
                TryPromoteTrayIcon(out f, out c);
                Dbg.Log("tray promote tick " + trayPromoteTries + " found=" + f + " changed=" + c);
                if (c)
                {
                    trayPromoteTimer.Stop();
                    RefreshTrayIcon();
                }
                else if (f || trayPromoteTries >= 10)
                {
                    trayPromoteTimer.Stop();
                }
            };
            trayPromoteTimer.Start();
        }

        private static Icon MakeGrayIcon(Icon source)
        {
            using (Bitmap src = source.ToBitmap())
            using (Bitmap gray = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(gray))
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ColorMatrix cm = new ColorMatrix(new float[][]
                    {
                        new float[] { 0.299f, 0.299f, 0.299f, 0f, 0f },
                        new float[] { 0.587f, 0.587f, 0.587f, 0f, 0f },
                        new float[] { 0.114f, 0.114f, 0.114f, 0f, 0f },
                        new float[] { 0f, 0f, 0f, 1f, 0f },
                        new float[] { 0f, 0f, 0f, 0f, 1f }
                    });
                    ia.SetColorMatrix(cm);
                    g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height),
                        0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                }
                IntPtr h = gray.GetHicon();
                try
                {
                    using (Icon tmp = Icon.FromHandle(h))
                        return (Icon)tmp.Clone();
                }
                finally
                {
                    NativeMethods.DestroyIcon(h);
                }
            }
        }

        private void RefreshTrayIcon()
        {
            try
            {
                tray.Visible = false;
                tray.Visible = true;
            }
            catch { }
        }

        private static bool TryPromoteTrayIcon(out bool found, out bool changed)
        {
            found = false;
            changed = false;
            try
            {
                using (RegistryKey root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings", true))
                {
                    if (root == null) return false;
                    string exe = Application.ExecutablePath;
                    foreach (string name in root.GetSubKeyNames())
                    {
                        try
                        {
                            using (RegistryKey sub = root.OpenSubKey(name, true))
                            {
                                if (sub == null) continue;
                                string path = sub.GetValue("ExecutablePath") as string;
                                if (path == null) continue;
                                if (!string.Equals(Environment.ExpandEnvironmentVariables(path), exe, StringComparison.OrdinalIgnoreCase))
                                    continue;
                                found = true;
                                object val = sub.GetValue("IsPromoted");
                                int promoted = 0;
                                if (val is int) promoted = (int)val;
                                else if (val != null)
                                {
                                    try { promoted = Convert.ToInt32(val, CultureInfo.InvariantCulture); }
                                    catch { }
                                }
                                if (promoted != 1)
                                {
                                    sub.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                                    changed = true;
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return found;
        }

        private void ToggleWaitLoop()
        {
            while (true)
            {
                try { toggleEvent.WaitOne(); }
                catch { break; }
                try
                {
                    window.BeginInvoke(new MethodInvoker(delegate
                    {
                        if (!settingsOpen) ToggleMode();
                    }));
                }
                catch { break; }
            }
        }

        private void OpenSettings()
        {
            if (settingsOpen) return;
            settingsOpen = true;
            paused = true;
            downKeys.Clear();
            swallowUp.Clear();
            try
            {
                if (active) ClearComposition();
                using (SettingsForm dlg = new SettingsForm())
                {
                    dlg.ShowDialog();
                }
            }
            finally
            {
                paused = false;
                settingsOpen = false;
                downKeys.Clear();
                swallowUp.Clear();
                ScheduleUi();
            }
        }

        public void StartActiveMode()
        {
            if (!active) ToggleMode();
        }

        private static bool IsStartupEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    if (k == null) return false;
                    string v = k.GetValue("BihuaIME") as string;
                    return v != null && v.Length > 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private static void SetStartup(bool on)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
            {
                if (k == null) throw new InvalidOperationException("无法打开启动项注册表");
                if (on) k.SetValue("BihuaIME", "\"" + Application.ExecutablePath + "\"");
                else k.DeleteValue("BihuaIME", false);
            }
        }

        private void OpenHelp()
        {
            string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "使用说明.txt");
            if (File.Exists(p))
            {
                try
                {
                    System.Diagnostics.Process.Start(p);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("打开说明失败：" + ex.Message, "笔画输入法");
                }
            }
            else
            {
                MessageBox.Show("找不到 使用说明.txt（应与本程序放在同一个文件夹）", "笔画输入法");
            }
        }

        private bool CtrlDown()
        {
            return (NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0;
        }

        private bool AltDown()
        {
            return (NativeMethods.GetAsyncKeyState(0x12) & 0x8000) != 0;
        }

        private bool ShiftDown()
        {
            return (NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0;
        }

        private bool CtrlOrAltDown()
        {
            return CtrlDown() || AltDown();
        }

        private static bool IsModifier(int vk)
        {
            return vk == 0x10 || vk == 0xA0 || vk == 0xA1   // Shift
                || vk == 0x11 || vk == 0xA2 || vk == 0xA3   // Ctrl
                || vk == 0x12 || vk == 0xA4 || vk == 0xA5;  // Alt
        }

        private static bool IsCommandKey(int vk)
        {
            if (KeyMap.CandidateIndexForVk(vk) >= 0) return true;
            switch (vk)
            {
                case 0x08: // Backspace
                case 0x09: // Tab
                case 0x0D: // Enter
                case 0x20: // Space
                case 0x21: // PageUp
                case 0x22: // PageDown
                case 0x25: // Left
                case 0x26: // Up
                case 0x27: // Right
                case 0x28: // Down
                case 0xBD: // -
                case 0xBB: // =
                case 0xDB: // [
                case 0xDD: // ]
                    return true;
            }
            return false;
        }

        private IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (Dbg.On) Dbg.Log("cb nCode=" + nCode + " wParam=" + wParam.ToInt64());
            if (nCode < 0)
                return NativeMethods.CallNextHookEx(hook, nCode, wParam, lParam);

            int msg = wParam.ToInt32();
            bool isDown = msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN;
            bool isUp = msg == NativeMethods.WM_KEYUP || msg == NativeMethods.WM_SYSKEYUP;
            if (!isDown && !isUp)
                return NativeMethods.CallNextHookEx(hook, nCode, wParam, lParam);
            if (paused)
                return NativeMethods.CallNextHookEx(hook, nCode, wParam, lParam);

            NativeMethods.KBDLLHOOKSTRUCT k = (NativeMethods.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(
                lParam, typeof(NativeMethods.KBDLLHOOKSTRUCT));
            int vk = (int)k.vkCode;
            if (Dbg.On) Dbg.Log("key " + (isDown ? "D" : "U") + " vk=" + vk + " active=" + active + " code=" + code + " flags=" + k.flags);
            if (injecting)
                return NativeMethods.CallNextHookEx(hook, nCode, wParam, lParam);

            if (isUp)
            {
                downKeys.Remove(vk);
                if (swallowUp.Remove(vk))
                    return (IntPtr)1;
                return NativeMethods.CallNextHookEx(hook, nCode, wParam, lParam);
            }

            bool wasDown = !downKeys.Add(vk); // 按住不放产生的自动重复

            if (active)
            {
                if (IsModifier(vk) || CtrlOrAltDown())
                    return NativeMethods.CallNextHookEx(hook, nCode, wParam, lParam);
                if (swallowUp.Contains(vk))
                    return (IntPtr)1;

                int digit = KeyMap.StrokeForVk(vk);
                if (digit > 0)
                {
                    if (!wasDown) AddStroke(digit);
                    swallowUp.Add(vk);
                    return (IntPtr)1;
                }

                if (code.Length > 0)
                {
                    if (vk == 0x1B) // Esc：只取消当前笔画，不关闭笔画输入
                    {
                        if (!wasDown) ClearComposition();
                        swallowUp.Add(vk);
                        return (IntPtr)1;
                    }

                    if (IsCommandKey(vk))
                    {
                        if (!wasDown) HandleCommand(vk);
                        swallowUp.Add(vk);
                        return (IntPtr)1;
                    }

                    // 其它键：取消正在输入的笔画，但笔画输入保持开启，并把按键交给当前程序
                    if (!wasDown) ClearComposition();
                    return NativeMethods.CallNextHookEx(hook, nCode, wParam, lParam);
                }

                // 没有正在输入的笔画：所有非映射键照常送给当前程序/系统输入法，模式保持锁定
                return NativeMethods.CallNextHookEx(hook, nCode, wParam, lParam);
            }

            return NativeMethods.CallNextHookEx(hook, nCode, wParam, lParam);
        }

        private bool IsOwnProcessForeground()
        {
            try
            {
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                uint pid;
                NativeMethods.GetWindowThreadProcessId(fg, out pid);
                return (int)pid == selfPid;
            }
            catch
            {
                return false;
            }
        }

        private void OnForegroundChanged(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            Dbg.Log("foreground changed hwnd=" + hwnd.ToInt64());
            SwapKeyboardHook();
        }

        // Install the new hook first, then drop the old one (no message pump in between),
        // so a key held across the swap is neither lost nor seen twice.
        private void SwapKeyboardHook()
        {
            try
            {
                if (hookProc == null) return;
                IntPtr newHook = NativeMethods.SetWindowsHookEx(
                    NativeMethods.WH_KEYBOARD_LL,
                    hookProc,
                    NativeMethods.GetModuleHandle(null),
                    0);
                if (newHook == IntPtr.Zero)
                {
                    Dbg.Log("rearm failed err=" + Marshal.GetLastWin32Error());
                    return;
                }
                IntPtr old = hook;
                hook = newHook;
                if (old != IntPtr.Zero)
                    NativeMethods.UnhookWindowsHookEx(old);
                Dbg.Log("rearmed hook=" + newHook.ToInt64());
            }
            catch (Exception ex)
            {
                Dbg.Log("rearm ERROR " + ex);
            }
        }

        private void ToggleMode()
        {
            Dbg.Log("ToggleMode active=" + active + " -> " + (!active));
            active = !active;
            code = "";
            candidates = new List<Entry>();
            total = 0;
            page = 0;
            hi = 0;
            needRefresh = false;
            hintActive = active;
            hintTimer.Stop();
            if (active) hintTimer.Start();
            ScheduleUi();
        }

        private void SetMode(bool on)
        {
            if (on == active) return;
            ToggleMode();
        }

        private void ClearComposition()
        {
            code = "";
            candidates = new List<Entry>();
            total = 0;
            page = 0;
            hi = 0;
            needRefresh = false;
            hintActive = false;
            hintTimer.Stop();
            ScheduleUi();
        }

        private void AddStroke(int digit)
        {
            code += digit == 6 ? "?" : digit.ToString(CultureInfo.InvariantCulture);
            Dbg.Log("AddStroke code=" + code);
            hintActive = false;
            hintTimer.Stop();
            needRefresh = true;
            ScheduleUi();
        }

        private void EnsureCandidates()
        {
            if (needRefresh)
            {
                RefreshCandidates();
                needRefresh = false;
            }
        }

        private void RefreshCandidates()
        {
            if (code.Length == 0)
            {
                candidates = new List<Entry>();
                total = 0;
                page = 0;
                hi = 0;
                return;
            }
            int t;
            candidates = ZiKu.Search(code, out t);
            total = t;
            page = 0;
            hi = 0;
        }

        private void HandleCommand(int vk)
        {
            EnsureCandidates();
            int slot = KeyMap.CandidateIndexForVk(vk);
            if (slot >= 0)
            {
                int idx = page * PageSize + slot;
                if (idx < candidates.Count) PickIndex(idx);
                return;
            }
            switch (vk)
            {
                case 0x20: // 空格
                case 0x0D: // 回车
                    PickIndex(page * PageSize + hi);
                    break;
                case 0x09: // Tab
                    MoveHi(ShiftDown() ? -1 : 1);
                    break;
                case 0x25: // ←
                    MoveHi(-1);
                    break;
                case 0x27: // →
                    MoveHi(1);
                    break;
                case 0x26: // ↑
                case 0x21: // PageUp
                case 0xBD: // -
                case 0xDB: // [
                    PageMove(-1);
                    break;
                case 0x28: // ↓
                case 0x22: // PageDown
                case 0xBB: // =
                case 0xDD: // ]
                    PageMove(1);
                    break;
                case 0x08: // Backspace 删一笔
                    code = code.Substring(0, code.Length - 1);
                    needRefresh = true;
                    ScheduleUi();
                    break;
            }
        }

        private void PageMove(int delta)
        {
            if (candidates.Count == 0) return;
            int pages = (candidates.Count + PageSize - 1) / PageSize;
            int np = page + delta;
            if (np < 0) np = 0;
            if (np >= pages) np = pages - 1;
            if (np != page)
            {
                page = np;
                hi = 0;
                ScheduleUi();
            }
        }

        private void MoveHi(int delta)
        {
            if (candidates.Count == 0) return;
            int n = Math.Min(PageSize, candidates.Count - page * PageSize);
            int h = hi + delta;
            int pages = (candidates.Count + PageSize - 1) / PageSize;
            if (h >= n)
            {
                if (page < pages - 1)
                {
                    page++;
                    hi = 0;
                }
                else
                {
                    hi = n - 1;
                }
            }
            else if (h < 0)
            {
                if (page > 0)
                {
                    page--;
                    hi = Math.Min(PageSize, candidates.Count - page * PageSize) - 1;
                }
                else
                {
                    hi = 0;
                }
            }
            else
            {
                hi = h;
            }
            ScheduleUi();
        }

        public void PickIndex(int idx)
        {
            if (idx < 0 || idx >= candidates.Count) return;
            string ch = candidates[idx].Char;

            code = "";
            candidates = new List<Entry>();
            total = 0;
            page = 0;
            hi = 0;
            needRefresh = false;
            hintActive = false;
            hintTimer.Stop();
            ScheduleUi();

            window.BeginInvoke(new MethodInvoker(delegate { SendText(ch); }));
        }

        private void ScheduleUi()
        {
            if (uiScheduled) return;
            uiScheduled = true;
            window.BeginInvoke(new MethodInvoker(delegate { UpdateUi(); }));
        }

        private void UpdateUi()
        {
            uiScheduled = false;
            Dbg.Log("UpdateUi active=" + active + " code=" + code + " cand=" + candidates.Count);
            try
            {
                if (!active)
                {
                    window.HideWindow();
                    UpdateTrayText();
                    return;
                }
                if (code.Length == 0)
                {
                    if (hintActive)
                    {
                        window.ShowHint(GetAnchor(), KeyMap.HintText());
                    }
                    else
                    {
                        window.HideWindow();
                    }
                    UpdateTrayText();
                    return;
                }
                EnsureCandidates();
                Point anchor = GetAnchor();
                Dbg.Log("anchor=" + anchor.X + "," + anchor.Y);
                window.ShowCandidates(code, candidates, page, hi, total, anchor);
                Dbg.Log("ShowCandidates done visible=" + window.Visible + " bounds=" + window.Bounds);
                UpdateTrayText();
                Dbg.Log("UpdateUi done");
            }
            catch (Exception ex)
            {
                Dbg.Log("UpdateUi ERROR " + ex);
            }
        }

        private Point GetAnchor()
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                uint pid;
                uint tid = NativeMethods.GetWindowThreadProcessId(fg, out pid);
                NativeMethods.GUITHREADINFO gti = new NativeMethods.GUITHREADINFO();
                gti.cbSize = Marshal.SizeOf(typeof(NativeMethods.GUITHREADINFO));
                if (NativeMethods.GetGUIThreadInfo(tid, ref gti)
                    && gti.hwndCaret != IntPtr.Zero
                    && (gti.rcCaret.Right > gti.rcCaret.Left || gti.rcCaret.Bottom > gti.rcCaret.Top))
                {
                    NativeMethods.POINT p = new NativeMethods.POINT();
                    p.X = gti.rcCaret.Left;
                    p.Y = gti.rcCaret.Bottom;
                    if (NativeMethods.ClientToScreen(gti.hwndCaret, ref p))
                        return new Point(p.X, p.Y);
                }
            }
            NativeMethods.POINT cur = new NativeMethods.POINT();
            if (NativeMethods.GetCursorPos(ref cur))
                return new Point(cur.X + 8, cur.Y + 14);
            return new Point(200, 200);
        }

        private static void SendText(string text)
        {
            injecting = true;
            try
            {
                SendTextCore(text);
            }
            finally
            {
                injecting = false;
            }
        }

        private static void SendTextCore(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                NativeMethods.INPUT down = new NativeMethods.INPUT();
                down.type = 1; // INPUT_KEYBOARD
                down.U.ki.wVk = 0;
                down.U.ki.wScan = (ushort)text[i];
                down.U.ki.dwFlags = 0x0004; // KEYEVENTF_UNICODE
                down.U.ki.time = 0;
                down.U.ki.dwExtraInfo = IntPtr.Zero;

                NativeMethods.INPUT[] inputs = new NativeMethods.INPUT[2];
                inputs[0] = down;
                inputs[1] = down;
                inputs[1].U.ki.dwFlags = 0x0004 | 0x0002; // KEYEVENTF_UNICODE | KEYEVENTF_KEYUP

                NativeMethods.SendInput(2, inputs, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
            }
        }

        private void ExitApp()
        {
            Cleanup();
            tray.Visible = false;
            window.Close();
            this.ExitThread();
        }

        private void Cleanup()
        {
            if (cleanedUp) return;
            cleanedUp = true;
            try
            {
                if (rearmTimer != null) rearmTimer.Stop();
                if (winEventHook != IntPtr.Zero)
                {
                    NativeMethods.UnhookWinEvent(winEventHook);
                    winEventHook = IntPtr.Zero;
                }
            }
            catch { }
            try
            {
                if (hook != IntPtr.Zero)
                {
                    NativeMethods.UnhookWindowsHookEx(hook);
                    hook = IntPtr.Zero;
                }
            }
            catch { }
            try
            {
                tray.Visible = false;
                tray.Dispose();
            }
            catch { }
            try
            {
                window.HideWindow();
            }
            catch { }
            try
            {
                toggleEvent.Dispose();
            }
            catch { }
            try
            {
                if (trayPromoteTimer != null) trayPromoteTimer.Dispose();
            }
            catch { }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool startActive = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--debug")
                    Environment.SetEnvironmentVariable("BIHUA_DEBUG", "1");
                else if (args[i] == "--toggle")
                    startActive = true;
            }

            if (args.Length > 0 && args[0] == "--selftest")
            {
                SelfTest(args.Length > 1 ? args[1] : null);
                return;
            }

            bool createdNew;
            using (Mutex mtx = new Mutex(true, "Local\\BihuaIME.SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    SignalToggle();
                    return;
                }

                KeyMap.Load();

                try
                {
                    NativeMethods.SetProcessDPIAware();
                }
                catch { }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                ImeContext context = new ImeContext();
                if (startActive) context.StartActiveMode();
                Dbg.Log("before Run");
                Application.Run(context);
                Dbg.Log("after Run");
            }
        }

        private static void SignalToggle()
        {
            for (int i = 0; i < 40; i++)
            {
                try
                {
                    using (EventWaitHandle ev = EventWaitHandle.OpenExisting("Local\\BihuaIME.Toggle"))
                    {
                        ev.Set();
                        return;
                    }
                }
                catch (WaitHandleCannotBeOpenedException)
                {
                    Thread.Sleep(25);
                }
                catch
                {
                    return;
                }
            }
        }

        private static void SelfTest(string outPath)
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                ZiKu.Load();
                sb.AppendLine("entries=" + ZiKu.All.Count);
                string[] samples = { "一", "二", "三", "人", "你", "好", "鲸", "了", "是", "的", "我" };
                for (int i = 0; i < samples.Length; i++)
                {
                    Entry found = null;
                    for (int j = 0; j < ZiKu.All.Count; j++)
                    {
                        if (ZiKu.All[j].Char == samples[i]) { found = ZiKu.All[j]; break; }
                    }
                    sb.AppendLine(samples[i] + " => " + (found == null ? "MISSING" : (found.Code + " " + found.Pinyin + " f=" + found.Freq)));
                }

                string[] codes = { "1", "11", "12", "34", "52", "3235234", "1?3", "1??" };
                for (int c = 0; c < codes.Length; c++)
                {
                    int total;
                    List<Entry> res = ZiKu.Search(codes[c], out total);
                    sb.Append("search " + codes[c] + " total=" + total + " top=");
                    int n = Math.Min(12, res.Count);
                    for (int i = 0; i < n; i++) sb.Append(res[i].Char);
                    sb.AppendLine();
                }

                sb.AppendLine("INPUT size=" + Marshal.SizeOf(typeof(NativeMethods.INPUT)) + " (x64 expect 40)");
                sb.AppendLine("OK");
            }
            catch (Exception ex)
            {
                sb.AppendLine("ERROR " + ex);
            }
            if (string.IsNullOrEmpty(outPath))
                outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "selftest.txt");
            File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
        }
    }
}
