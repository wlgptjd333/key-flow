using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace KeyFlow
{
    // ───────────────────────── Win32 ─────────────────────────
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT { public uint type; public InputUnion u; }
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT { public uint vkCode; public uint scanCode; public uint flags; public uint time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData; public uint flags; public uint time; public IntPtr extra; }

        public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        public delegate bool EnumProc(IntPtr h, IntPtr l);

        [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr h, ref POINT p);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int val, int size);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint p);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint p);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref POINT l);
        [DllImport("imm32.dll")] public static extern IntPtr ImmGetContext(IntPtr h);
        [DllImport("imm32.dll")] public static extern bool ImmReleaseContext(IntPtr h, IntPtr ctx);
        [DllImport("imm32.dll", CharSet = CharSet.Unicode)] public static extern int ImmGetCompositionStringW(IntPtr ctx, int index, IntPtr buf, int len);

        /// 한글 조합 중인지 (조합 중에 글자 색을 바꾸면 조합이 깨질 수 있어서)
        public static bool ImeComposing(IntPtr h)
        {
            try
            {
                IntPtr ctx = ImmGetContext(h);
                if (ctx == IntPtr.Zero) return false;
                try { return ImmGetCompositionStringW(ctx, 0x0008, IntPtr.Zero, 0) > 0; }   // GCS_COMPSTR
                finally { ImmReleaseContext(h, ctx); }
            }
            catch { return false; }
        }

        static readonly int InputSize = Marshal.SizeOf(typeof(INPUT));

        public static void SendKeyRaw(int vk, bool up)
        {
            var inp = new INPUT();
            inp.type = 1;
            // 한영 / 한자는 자판마다 스캔코드가 달라 왼쪽 Alt 등으로 읽힐 수 있어서 가상 키로 보냄
            ushort scan = vk == 0x15 || vk == 0x19 ? (ushort)0 : (ushort)MapVirtualKey((uint)vk, 0);
            uint flags = 0;
            if (scan != 0) flags |= 0x0008;
            if (KeyNames.IsExtended(vk)) flags |= 0x0001;
            if (up) flags |= 0x0002;
            inp.u.ki.wVk = scan != 0 ? (ushort)0 : (ushort)vk;
            inp.u.ki.wScan = scan;
            inp.u.ki.dwFlags = flags;
            SendInput(1, new[] { inp }, InputSize);
        }

        public static void SendUnicode(char ch, bool up)
        {
            var inp = new INPUT();
            inp.type = 1;
            inp.u.ki.wScan = ch;
            inp.u.ki.dwFlags = 0x0004 | (up ? 0x0002u : 0u);
            SendInput(1, new[] { inp }, InputSize);
        }

        public static void SendMouse(uint flags, int dx, int dy)
        {
            var inp = new INPUT();
            inp.type = 0;
            inp.u.mi.dx = dx; inp.u.mi.dy = dy; inp.u.mi.dwFlags = flags;
            SendInput(1, new[] { inp }, InputSize);
        }

        /// 실제 마우스처럼 커서를 (x, y) 로 옮기는 이동 이벤트를 보냄 (가상 데스크톱 전체 기준 절대 좌표).
        /// SetCursorPos 는 커서만 순간이동시키고 이동 이벤트를 만들지 않아서, 게임(Roblox 등)이 위치가 바뀐 걸 모를 수 있음.
        public static void SendMouseAbsolute(int x, int y)
        {
            int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77);   // SM_XVIRTUALSCREEN, SM_YVIRTUALSCREEN
            int vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);   // SM_CXVIRTUALSCREEN, SM_CYVIRTUALSCREEN
            if (vw <= 1 || vh <= 1) return;
            int nx = (int)Math.Round((x - vx) * 65535.0 / (vw - 1));
            int ny = (int)Math.Round((y - vy) * 65535.0 / (vh - 1));
            SendMouse(0x0001 | 0x8000 | 0x4000, nx, ny);   // MOVE | ABSOLUTE | VIRTUALDESK
        }

        /// 마우스 휠: clicks 가 양수면 위로, 음수면 아래로
        public static void SendWheel(int clicks)
        {
            var inp = new INPUT();
            inp.type = 0;
            inp.u.mi.dwFlags = 0x0800;
            inp.u.mi.mouseData = unchecked((uint)(clicks * 120));
            SendInput(1, new[] { inp }, InputSize);
        }

        /// 화면 좌표를 물리 픽셀로 통일 (배율이 다른 모니터가 섞여 있어도 클릭 위치가 정확하도록)
        public static void EnableDpiAwareness()
        {
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch { }
            try { SetProcessDPIAware(); } catch { }
        }

        public static uint ProcessOf(IntPtr h)
        {
            uint pid; GetWindowThreadProcessId(h, out pid); return pid;
        }

        public static string ProcessName(uint pid)
        {
            try { using (var p = System.Diagnostics.Process.GetProcessById((int)pid)) return p.ProcessName; }
            catch { return ""; }
        }

        /// 지정한 창을 맨 앞으로 가져옴 (시작 버튼을 누른 뒤 원래 쓰던 창으로 돌아갈 때 사용)
        public static bool ForceForeground(IntPtr h)
        {
            if (h == IntPtr.Zero || !IsWindow(h)) return false;
            if (IsIconic(h)) ShowWindow(h, 9);
            IntPtr fg = GetForegroundWindow();
            if (fg == h) return true;
            uint pid;
            uint fgThread = GetWindowThreadProcessId(fg, out pid);
            uint me = GetCurrentThreadId();
            bool att = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
            BringWindowToTop(h);
            SetForegroundWindow(h);
            if (att) AttachThreadInput(me, fgThread, false);
            return GetForegroundWindow() == h;
        }

        public static string WindowTitle(IntPtr h)
        {
            var sb = new StringBuilder(256);
            GetWindowText(h, sb, 256);
            return sb.ToString();
        }

        /// 작업 표시줄 · 바탕 화면 · 시작 메뉴처럼 매크로를 쓸 창이 아닌 Windows 자체 창
        public static bool IsShellWindow(IntPtr h)
        {
            var sb = new StringBuilder(256);
            GetClassName(h, sb, 256);
            return IsShellClass(sb.ToString());
        }

        public static bool IsShellClass(string name)
        {
            switch (name)
            {
                case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd": case "Progman": case "WorkerW":
                case "TaskListThumbnailWnd": case "MultitaskingViewFrame": case "XamlExplorerHostIslandWindow": case "ForegroundStaging":
                case "NotifyIconOverflowWindow": case "TopLevelWindowForOverflowXamlIsland": case "TaskSwitcherWnd":
                case "Windows.UI.Core.CoreWindow":   // 시작 메뉴 · 검색 · 알림 (스토어 앱의 바깥 창은 ApplicationFrameWindow)
                    return true;
            }
            return false;
        }

        /// 창의 안쪽(제목 줄 · 테두리 뺀 부분)이 화면 어디에 있는지. 최소화됐거나 알 수 없으면 빈 사각형
        public static Rectangle ClientBounds(IntPtr h)
        {
            RECT r; var p = new POINT();
            if (h == IntPtr.Zero || IsIconic(h) || !GetClientRect(h, out r) || r.R <= 0 || r.B <= 0 || !ClientToScreen(h, ref p)) return Rectangle.Empty;
            return new Rectangle(p.X, p.Y, r.R, r.B);
        }

        public static bool IsCloaked(IntPtr h)
        {
            int v;
            try { return DwmGetWindowAttribute(h, 14, out v, 4) == 0 && v != 0; } catch { return false; }
        }
    }

}
