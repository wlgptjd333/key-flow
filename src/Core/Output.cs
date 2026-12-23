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
    // ───────────────────────── 입력 보내기 ─────────────────────────
    interface IOut
    {
        void Key(int vk, bool up);
        void Move(int x, int y);
        void Btn(string b, bool up, bool hasPos, int x, int y);
        void Scroll(int clicks, bool hasPos, int x, int y);
        void Type(string text);
        /// 지금 입력을 보내면 안 되는 상태인지 (예: 다른 창으로 전환함). 참이면 실행기가 기다림.
        bool Blocked();
        string BlockedReason { get; }
        IntPtr Window { get; }
        string Describe();
    }

    static class HeldWait
    {
        /// 키나 버튼을 누른 채로 기다리기. 짧게 끊어 기다리면서 다른 창으로 갔는지 확인하고,
        /// 갔으면 pause 를 부름 (키를 떼고 돌아올 때까지 기다렸다가 다시 누름). 멈춰 있던 시간은 세지 않음.
        /// sleep / pause 는 정지 요청이 오면 true. 돌려주는 값도 정지 요청이면 true.
        public static bool Run(int ms, Func<int, bool> sleep, Func<long> clock, Func<bool> blocked, Func<bool> pause)
        {
            const int Step = 50;
            long left = ms;
            while (true)
            {
                long t = clock();
                if (sleep((int)Math.Max(0, Math.Min(Step, left)))) return true;
                left -= clock() - t;
                if (left <= 0) return false;
                if (blocked() && pause()) return true;
            }
        }
    }

    /// 실제 키보드/마우스처럼 입력 (활성 창이 받음).
    /// · 대상 프로그램이 없으면: 지금 켜진 창 어디든 입력 (전체)
    /// · 대상 프로그램이 있으면: 그 프로그램이 활성일 때만 입력하고, 다른 창으로 가면 일시정지
    /// 어느 경우든 KeyFlow 자기 창에는 입력하지 않음.
    class FgOut : IOut
    {
        readonly uint selfPid;
        readonly string targetProc;    // "" = 전체
        readonly string targetTitle;   // 스토어 앱(ApplicationFrameHost)처럼 프로세스 이름만으로 구분이 안 될 때
        readonly string targetName;    // 안내 문구용 이름
        string reason = "";

        // 테스트에서 실제 포커스를 바꾸지 않고 검사할 수 있도록 바꿔 끼울 수 있게 둠
        readonly Func<IntPtr> foreground;
        readonly Func<IntPtr, uint> processOf;
        readonly Func<uint, string> processName;
        readonly Func<IntPtr, string> titleOf;
        readonly Dictionary<uint, string> nameCache = new Dictionary<uint, string>();

        public FgOut(string targetProc, string targetTitle)
            : this(targetProc, targetTitle, (uint)System.Diagnostics.Process.GetCurrentProcess().Id,
                   Native.GetForegroundWindow, Native.ProcessOf, Native.ProcessName, Native.WindowTitle) { }

        public FgOut(string targetProc, string targetTitle, uint selfPid, Func<IntPtr> foreground,
                     Func<IntPtr, uint> processOf, Func<uint, string> processName, Func<IntPtr, string> titleOf)
        {
            this.targetProc = targetProc ?? "";
            this.targetTitle = targetTitle ?? "";
            this.targetName = this.targetTitle.Length > 0 ? this.targetTitle : this.targetProc;
            this.selfPid = selfPid;
            this.foreground = foreground; this.processOf = processOf; this.processName = processName; this.titleOf = titleOf;
        }

        public IntPtr Window { get { return IntPtr.Zero; } }
        public string BlockedReason { get { return reason; } }

        public bool Blocked()
        {
            IntPtr fg = foreground();
            if (fg == IntPtr.Zero) { reason = "활성 창이 없어요"; return true; }
            uint pid = processOf(fg);
            if (pid == selfPid) { reason = "KeyFlow 창에는 입력하지 않아요 — 매크로를 쓸 창을 클릭하세요"; return true; }
            if (targetProc.Length == 0) return false;   // 전체

            string name;
            if (!nameCache.TryGetValue(pid, out name)) { name = processName(pid) ?? ""; nameCache[pid] = name; }
            bool match = string.Equals(name, targetProc, StringComparison.OrdinalIgnoreCase);
            if (match && string.Equals(targetProc, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
            {
                string fgTitle = titleOf(fg) ?? "";
                match = string.Equals(fgTitle, targetTitle)
                    || (targetTitle.EndsWith("…") && fgTitle.StartsWith(targetTitle.Substring(0, targetTitle.Length - 1)));
            }
            if (!match) { reason = "'" + targetName + "' 창이 활성화되면 이어서 해요"; return true; }
            return false;
        }

        public void Key(int vk, bool up) { Native.SendKeyRaw(vk, up); }

        public void Scroll(int clicks, bool hasPos, int x, int y)
        {
            if (hasPos) Move(x, y);
            Native.SendWheel(clicks);
        }

        /// 게임은 보통 매 프레임(약 16ms) 입력을 읽어서, 이동과 클릭이 한 프레임 안에 몰리면
        /// 클릭이 예전 위치에서 일어난 걸로 처리되거나 무시됨. 그래서 사이사이 한 프레임 이상 쉼.
        const int FrameMs = 20;
        const int HoverMs = 70;

        public void Move(int x, int y)
        {
            Native.SetCursorPos(x, y);
            Native.SendMouseAbsolute(x, y);                       // 실제 이동 이벤트 (Roblox 등은 이걸 봐야 위치를 갱신함)
            Thread.Sleep(FrameMs);
            Native.SendMouse(0x0001, 1, 0);                       // 그래도 못 알아채는 게임을 위해 1px 흔들기
            Thread.Sleep(FrameMs);
            Native.SendMouse(0x0001, -1, 0);
            Native.SetCursorPos(x, y);                            // 마우스 가속 때문에 1px 어긋날 수 있어 정확히 맞춤
            Native.SendMouseAbsolute(x, y);
            // Roblox 버튼은 커서가 올라간(hover) 걸 먼저 알아야 클릭을 받음. 팝업처럼 막 나타난 버튼은
            // 그걸 알아채는 데 몇 프레임 걸려서, 클릭 전에 넉넉히 머무름 (30fps 에서도 2프레임 이상)
            Thread.Sleep(HoverMs);
        }

        public void Btn(string b, bool up, bool hasPos, int x, int y)
        {
            if (hasPos)
            {
                if (!up) Move(x, y);
                else
                {
                    // 누른 곳과 다른 곳에서 떼면(드래그) 실제로 옮겨야 게임에 전달됨. 같은 곳이면 바로 뗌
                    Native.POINT cur; Native.GetCursorPos(out cur);
                    if (Math.Abs(cur.X - x) > 1 || Math.Abs(cur.Y - y) > 1)
                    {
                        // 순간이동하면 드래그로 안 보는 게임이 있어서 중간 지점을 거쳐 끌고 감
                        const int steps = 10;
                        for (int i = 1; i < steps; i++)
                        {
                            int ix = cur.X + (x - cur.X) * i / steps, iy = cur.Y + (y - cur.Y) * i / steps;
                            Native.SetCursorPos(ix, iy); Native.SendMouseAbsolute(ix, iy);
                            Thread.Sleep(10);
                        }
                        Move(x, y);
                    }
                }
            }
            uint f;
            if (b == "right") f = up ? 0x0010u : 0x0008u;
            else if (b == "middle") f = up ? 0x0040u : 0x0020u;
            else f = up ? 0x0004u : 0x0002u;
            Native.SendMouse(f, 0, 0);
        }

        public void Type(string text)
        {
            foreach (char ch in text)
            {
                if (ch == '\n') { Native.SendKeyRaw(0x0D, false); Native.SendKeyRaw(0x0D, true); }
                else { Native.SendUnicode(ch, false); Native.SendUnicode(ch, true); }
            }
        }

        public string Describe() { return targetProc.Length == 0 ? "전체 (지금 켜진 창)" : targetName + " 에서만"; }
    }

    /// 백그라운드: 창에 직접 메시지로 보냄. 포커스와 마우스를 건드리지 않음.
    /// 메모장 같은 일반 프로그램은 받지만, 활성 창 입력만 받는 게임 등은 무시함.
    class BgOut : IOut
    {
        readonly IntPtr h; readonly string name;
        public BgOut(IntPtr hwnd, string procName) { h = hwnd; name = procName; }
        public IntPtr Window { get { return h; } }
        public string BlockedReason { get { return "'" + name + "' 창이 닫혔어요"; } }
        public bool Blocked() { return !Native.IsWindow(h); }

        public void Scroll(int clicks, bool hasPos, int x, int y)
        {
            var p = new Native.POINT();
            if (hasPos) { p.X = x; p.Y = y; } else Native.GetCursorPos(out p);
            int wp = unchecked((int)((uint)(ushort)(short)(clicks * 120) << 16));
            Native.PostMessage(h, 0x020A, (IntPtr)wp, (IntPtr)unchecked((int)(((uint)(ushort)p.Y << 16) | (ushort)p.X)));
        }

        public void Key(int vk, bool up)
        {
            int pvk = vk;
            if (vk == 0xA0 || vk == 0xA1) pvk = 0x10;
            if (vk == 0xA2 || vk == 0xA3) pvk = 0x11;
            if (vk == 0xA4 || vk == 0xA5) pvk = 0x12;
            uint scan = Native.MapVirtualKey((uint)vk, 0);
            uint lp = 1u | (scan << 16);
            if (KeyNames.IsExtended(vk)) lp |= 1u << 24;
            if (up) lp |= 0xC0000000u;
            uint msg = (pvk == 0x12) ? (up ? 0x105u : 0x104u) : (up ? 0x101u : 0x100u);
            Native.PostMessage(h, msg, (IntPtr)pvk, (IntPtr)unchecked((int)lp));
        }

        static IntPtr MakeLParam(int x, int y) { return (IntPtr)unchecked((int)(((uint)(ushort)y << 16) | (ushort)x)); }

        Native.POINT ToClient(bool hasPos, int x, int y)
        {
            var p = new Native.POINT();
            if (hasPos) { p.X = x; p.Y = y; } else Native.GetCursorPos(out p);
            Native.ScreenToClient(h, ref p);
            return p;
        }

        Native.POINT last;

        public void Move(int x, int y)
        {
            last = ToClient(true, x, y);
            Native.PostMessage(h, 0x0200, IntPtr.Zero, MakeLParam(last.X, last.Y));
        }

        public void Btn(string b, bool up, bool hasPos, int x, int y)
        {
            var p = (hasPos || !up) ? ToClient(hasPos, x, y) : last;
            last = p;
            uint msg; int mk;
            if (b == "right") { msg = up ? 0x0205u : 0x0204u; mk = 0x0002; }
            else if (b == "middle") { msg = up ? 0x0208u : 0x0207u; mk = 0x0010; }
            else { msg = up ? 0x0202u : 0x0201u; mk = 0x0001; }
            if (!up) Native.PostMessage(h, 0x0200, IntPtr.Zero, MakeLParam(p.X, p.Y));
            Native.PostMessage(h, msg, (IntPtr)(up ? 0 : mk), MakeLParam(p.X, p.Y));
        }

        public void Type(string text)
        {
            foreach (char ch in text) Native.PostMessage(h, 0x0102, (IntPtr)(ch == '\n' ? '\r' : ch), (IntPtr)1);
        }

        public string Describe() { return name + " (백그라운드)"; }
    }
}
