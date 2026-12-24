using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace KeyFlow
{
    partial class MainForm
    {
        // ─────────────────────── 실행 ───────────────────────
        bool managing;   // 매크로 관리 창이 열려 있음: 목록이 바뀌는 중이라 새로 시작하지 않음 (멈추기는 됨)

        void HotkeyPlay()
        {
            if (recording) { Flash("녹화 중이에요. 먼저 " + store.HotRec + " 로 녹화를 끝내세요.", WarnText, 3000); return; }
            if (playing) StopPlay();
            else if (!managing) StartPlay(Native.GetForegroundWindow() == Handle);
        }

        void MacroHotkey(Macro m)
        {
            if (recording) return;
            if (playing)
            {
                StopPlay();
                if (playingMacro != m && !managing) pendingStart = m;   // 다른 매크로면: 지금 것 멈추고 이걸 시작
                return;
            }
            if (managing) return;
            SelectMacro(m);
            StartPlay(Native.GetForegroundWindow() == Handle);
        }

        void StopPlay()
        {
            pendingStart = null;   // 다른 매크로로 넘어가는 중에 멈추면 그것도 시작하지 않음
            if (!playing) return;
            userStopped = true;
            stopEvt.Set();
        }

        /// 고른 줄(없으면 지금 줄이나 블록)만 한 번 실행해 보기
        void RunLines()
        {
            if (playing) { StopPlay(); return; }
            string only = EditOps.OnlySelected(EdState());
            if (only == null) { Flash("실행할 줄에 커서를 두거나 줄을 골라 주세요", WarnText, 3000); return; }
            StartPlay(true, only);
        }

        /// only: 전체 대신 이 스크립트를 한 번만 (줄 번호는 편집기와 같음)
        void StartPlay(bool fromOurWindow, string only = null)
        {
            if (playing || recording) return;
            SaveEditorToCur();
            CheckScript();
            string err; int el;
            var prog = ParseChecked(only ?? ed.Text, out err, out el);
            if (prog == null)
            {
                GoToLine(el); System.Media.SystemSounds.Beep.Play();
                Flash("⚠ " + (el + 1) + "번째 줄: " + err, RedText, 5000);
                return;
            }
            if (prog.Count == 0) { Flash("스크립트가 비어 있어요", WarnText, 3000); return; }

            IOut o; IntPtr fgTarget = IntPtr.Zero;
            bool countdown = false;
            string tname = string.IsNullOrEmpty(store.TargetTitle) ? store.Target : store.TargetTitle;
            if (store.Target == "")
            {
                // 전체: 지금 켜진 창 어디든
                o = new FgOut("", "");
                if (fromOurWindow)
                {
                    countdown = true;
                    if (lastOtherFg != IntPtr.Zero && Native.IsWindow(lastOtherFg)) fgTarget = lastOtherFg;
                }
            }
            else if (store.TargetBackground)
            {
                // 백그라운드: 창에 메시지로 직접 (일반 프로그램 전용)
                IntPtr h = FindTargetWindow(store.Target, store.TargetTitle);
                if (h == IntPtr.Zero) { Flash("'" + tname + "' 창을 못 찾았어요. 켜져 있는지 확인하세요.", RedText, 5000); return; }
                o = new BgOut(h, tname);
            }
            else
            {
                // 고른 프로그램이 활성일 때만 입력. 아직 안 켜져 있으면 켜질 때까지 기다림.
                o = new FgOut(store.Target, store.TargetTitle);
                if (fromOurWindow)
                {
                    IntPtr h = FindTargetWindow(store.Target, store.TargetTitle);
                    if (h != IntPtr.Zero) { countdown = true; fgTarget = h; }
                }
            }

            playing = true; userStopped = false; finishedOk = false; stopEvt.Reset();
            playingMacro = Cur; playInfinite = only == null && Cur.Infinite; playCount = only == null ? Math.Max(1, Cur.Count) : 1;
            playRep = 1; playLine = -1; playClock = Stopwatch.StartNew(); playDesc = o.Describe(); threadStatus = null;
            runImgDir = ImgDir; runImageTol = store.ImageTol;
            bool inf = playInfinite; int cnt = playCount;
            playThread = new Thread(() => RunThread(prog, o, countdown, fgTarget, inf, cnt));
            playThread.IsBackground = true;
            playThread.Start();
            UpdateButtons(); Tick();
            Notify("▶ " + (only == null ? playingMacro.Name : "고른 줄 실행") + " · " + store.HotPlay + " 로 정지", OkText);
        }

        bool Sleep(int ms) { return stopEvt.WaitOne(Math.Max(0, ms)); }

        void RunThread(List<Cmd> prog, IOut o, bool countdown, IntPtr fgTarget, bool infinite, int count)
        {
            var heldK = new HashSet<int>(); var heldB = new HashSet<string>();
            btnHasPos = false; playWaiting = null; frame = null; bgTarget = o.Window;
            Native.timeBeginPeriod(1);
            try
            {
                if (countdown)
                {
                    if (fgTarget != IntPtr.Zero)
                    {
                        threadStatus = "'" + Native.WindowTitle(fgTarget) + "' 창으로 전환해요…";
                        Native.ForceForeground(fgTarget);
                        if (Sleep(350)) return;
                    }
                    else
                    {
                        for (int i = 3; i > 0; i--)
                        {
                            threadStatus = i + "초 뒤 시작 — 매크로를 쓸 창(게임)을 클릭해 두세요";
                            if (Sleep(1000)) return;
                        }
                    }
                    threadStatus = null;
                }
                for (int r = 1; infinite || r <= count; r++)
                {
                    playRep = r;
                    var sw = Stopwatch.StartNew();
                    int res = Exec(prog, o, heldK, heldB);
                    if (res == R_STOP) return;
                    if (res == R_BREAK || res == R_END) break;
                    if (sw.ElapsedMilliseconds < 2 && Sleep(5)) return;
                }
                finishedOk = true;
            }
            catch (Exception ex)
            {
                threadStatus = null;
                int line = playLine;
                errorLineFromThread = line;
                errorFromThread = (line >= 0 ? (line + 1) + "번째 줄: " : "") + ex.Message;
            }
            finally
            {
                foreach (var k in heldK.ToList()) { try { o.Key(k, true); } catch { } }
                foreach (var b in heldB.ToList()) { try { o.Btn(b, true, false, 0, 0); } catch { } }
                Native.timeEndPeriod(1);
                threadStatus = null;
                playing = false; playLine = -1;
                try { BeginInvoke(new Action(OnPlayEnded)); } catch { }
            }
        }

        volatile string errorFromThread;
        volatile int errorLineFromThread = -1;

        static bool IsInputOp(string op)
        {
            switch (op)
            {
                case "press": case "down": case "up": case "click": case "mdown": case "mup":
                case "move": case "type": case "scroll": case "clickimg":
                    return true;
            }
            return false;
        }

        /// 입력을 보내면 안 되는 동안(다른 창으로 감 등) 기다림.
        /// 기다리는 동안 눌려 있던 키/버튼은 떼어 두고, 돌아오면 다시 누름.
        int WaitUntilAllowed(IOut o, HashSet<int> heldK, HashSet<string> heldB)
        {
            if (!o.Blocked()) return R_OK;
            var keys = heldK.ToList(); var btns = heldB.ToList();
            foreach (var k in keys) o.Key(k, true);
            foreach (var b in btns) o.Btn(b, true, false, 0, 0);
            while (o.Blocked())
            {
                threadStatus = "⏸ 일시정지 · " + o.BlockedReason;
                if (Sleep(150)) return R_STOP;
            }
            threadStatus = null;
            foreach (var k in keys) o.Key(k, false);
            foreach (var b in btns) o.Btn(b, false, btnHasPos, btnX, btnY);
            return Sleep(100) ? R_STOP : R_OK;   // 창이 다시 활성화된 직후 입력을 놓치지 않게 잠깐 대기
        }

        /// 누른 채로 기다리기: 도중에 다른 창으로 가면 바로 떼고, 돌아오면 다시 눌러서 남은 시간만큼 이어감. 정지면 true
        bool SleepHeld(int ms, IOut o, HashSet<int> heldK, HashSet<string> heldB)
        {
            if (heldK.Count + heldB.Count == 0) return Sleep(ms);
            var sw = Stopwatch.StartNew();
            return HeldWait.Run(ms, Sleep, () => sw.ElapsedMilliseconds, o.Blocked, () => WaitUntilAllowed(o, heldK, heldB) != R_OK);
        }

        /// press / click 의 누름 시간. 짧은 누름은 끊지 않음 (Alt+Tab 이나 새 창을 여는 클릭이 돌아온 뒤 한 번 더 눌리지 않게)
        bool SleepPress(int ms, IOut o, HashSet<int> heldK, HashSet<string> heldB)
        {
            return ms < 300 ? Sleep(ms) : SleepHeld(ms, o, heldK, heldB);
        }

        void PressBtn(IOut o, string b, bool hasPos, int x, int y, HashSet<string> heldB)
        {
            btnHasPos = hasPos; btnX = x; btnY = y;
            o.Btn(b, false, hasPos, x, y); heldB.Add(b);
        }

        // window 줄: 아래 좌표를 찍을 때의 창 자리. 그 창이 지금 있는 자리로 좌표를 옮김
        Cmd frame; IntPtr frameWnd, frameFg; int frameLook;

        void SetFrame(Cmd c)
        {
            if (frame == null || frame.Text != c.Text) { frameWnd = frameFg = IntPtr.Zero; frameLook = Environment.TickCount - 1000; }
            frame = c;
        }

        /// 지금 창 자리. 창 기준이 아니거나 창을 못 찾으면 false (적힌 좌표 그대로)
        bool FrameNow(out Rectangle from, out Rectangle to)
        {
            from = to = Rectangle.Empty;
            if (frame == null) return false;
            // 같은 게임을 여러 개 켜 뒀으면 지금 쓰는 창을 기준으로
            IntPtr fg = Native.GetForegroundWindow();
            if (bgTarget != IntPtr.Zero) { if (IsFrameWindow(bgTarget)) frameWnd = bgTarget; }
            else if (fg != frameFg) { frameFg = fg; if (IsFrameWindow(fg)) frameWnd = fg; }
            if (frameWnd == IntPtr.Zero || !Native.IsWindow(frameWnd))
            {
                frameWnd = IntPtr.Zero;
                if (Environment.TickCount - frameLook < 1000) return false;   // 창 목록 훑기는 1초에 한 번만
                frameLook = Environment.TickCount;
                frameWnd = FindTargetWindow(frame.Text, null);
            }
            from = new Rectangle(frame.RX, frame.RY, frame.RW, frame.RH);
            to = Native.ClientBounds(frameWnd);
            return !to.IsEmpty;
        }

        IntPtr bgTarget;   // 백그라운드로 보내는 창 (아니면 0)

        bool IsFrameWindow(IntPtr h)
        {
            if (h == IntPtr.Zero || h == frameWnd) return h != IntPtr.Zero;
            return Native.GetWindow(h, 4) == IntPtr.Zero && string.Equals(Native.ProcessName(Native.ProcessOf(h)), frame.Text, StringComparison.OrdinalIgnoreCase);
        }

        Point At(int x, int y)
        {
            Rectangle from, to;
            return FrameNow(out from, out to) ? WinFrame.Map(from, to, x, y) : new Point(x, y);
        }

        int Exec(List<Cmd> cmds, IOut o, HashSet<int> heldK, HashSet<string> heldB)
        {
            foreach (var c in cmds)
            {
                if (stopEvt.WaitOne(0)) return R_STOP;
                playLine = c.Line;
                if (IsInputOp(c.Op))
                {
                    int g = WaitUntilAllowed(o, heldK, heldB);
                    if (g != R_OK) return g;
                }
                switch (c.Op)
                {
                    case "press":
                        foreach (var k in c.Keys) { o.Key(k, false); heldK.Add(k); }
                        if (SleepPress(c.A, o, heldK, heldB)) return R_STOP;
                        for (int i = c.Keys.Length - 1; i >= 0; i--) { o.Key(c.Keys[i], true); heldK.Remove(c.Keys[i]); }
                        break;
                    case "down":
                        foreach (var k in c.Keys) { o.Key(k, false); heldK.Add(k); }
                        break;
                    case "up":
                        for (int i = c.Keys.Length - 1; i >= 0; i--) { o.Key(c.Keys[i], true); heldK.Remove(c.Keys[i]); }
                        break;
                    case "wait":
                        {
                            int ms = c.B > c.A ? rnd.Next(c.A, c.B + 1) : c.A;
                            if (SleepHeld(ms, o, heldK, heldB)) return R_STOP;
                            break;
                        }
                    case "window": SetFrame(c); break;
                    case "click":
                        {
                            var p = At(c.A, c.B);
                            PressBtn(o, c.Btn, c.HasPos, p.X, p.Y, heldB);
                            if (SleepPress(c.C, o, heldK, heldB)) return R_STOP;
                            o.Btn(c.Btn, true, c.HasPos, p.X, p.Y); heldB.Remove(c.Btn);
                            break;
                        }
                    case "mdown": { var p = At(c.A, c.B); PressBtn(o, c.Btn, c.HasPos, p.X, p.Y, heldB); break; }
                    case "mup": { var p = At(c.A, c.B); o.Btn(c.Btn, true, c.HasPos, p.X, p.Y); heldB.Remove(c.Btn); break; }
                    case "move": { var p = At(c.A, c.B); o.Move(p.X, p.Y); btnHasPos = true; btnX = p.X; btnY = p.Y; break; }
                    case "type":
                        {
                            // 한 글자씩 보내면서 매번 정지/일시정지를 확인 (긴 글자가 다른 창으로 새지 않게)
                            string t = c.Text;
                            for (int i = 0; i < t.Length; i++)
                            {
                                int len = (char.IsHighSurrogate(t[i]) && i + 1 < t.Length && char.IsLowSurrogate(t[i + 1])) ? 2 : 1;
                                if (i > 0)
                                {
                                    if (Sleep(8)) return R_STOP;
                                    int g = WaitUntilAllowed(o, heldK, heldB);
                                    if (g != R_OK) return g;
                                }
                                o.Type(t.Substring(i, len));
                                i += len - 1;
                            }
                            break;
                        }
                    case "scroll": { var p = At(c.A, c.B); o.Scroll(c.Count, c.HasPos, p.X, p.Y); break; }
                    case "break": return R_BREAK;
                    case "stop": return R_END;
                    case "loop":
                        {
                            if (c.Body.Count == 0) break;
                            for (int i = 0; c.Count == 0 || i < c.Count; i++)
                            {
                                var sw = Stopwatch.StartNew();
                                int r = Exec(c.Body, o, heldK, heldB);
                                if (r == R_BREAK) break;
                                if (r != R_OK) return r;
                                if (sw.ElapsedMilliseconds < 1 && Sleep(1)) return R_STOP;
                            }
                            break;
                        }
                    case "if":
                        {
                            if (o.Window == IntPtr.Zero)
                            {
                                int g = WaitUntilAllowed(o, heldK, heldB);
                                if (g != R_OK) return g;
                            }
                            bool ok = Check(c, o);
                            if (c.Not) ok = !ok;
                            var body = ok ? c.Body : c.Else;
                            if (body != null)
                            {
                                int r = Exec(body, o, heldK, heldB);
                                if (r != R_OK) return r;
                            }
                            break;
                        }
                    case "waitimg":
                    case "waitcolor":
                        {
                            var sw = Stopwatch.StartNew(); long blind = blindMs;
                            playWaiting = c.Op == "waitimg" ? c.Name : "색 " + Hex(c.Rgb);
                            while (true)
                            {
                                if (o.Window == IntPtr.Zero && o.Blocked())
                                {
                                    sw.Stop();
                                    int g = WaitUntilAllowed(o, heldK, heldB);
                                    if (g != R_OK) return g;
                                    sw.Start();
                                }
                                if (Check(c, o)) break;
                                if (c.Timeout > 0 && sw.ElapsedMilliseconds - (blindMs - blind) >= c.Timeout) break;
                                if (Sleep(120)) return R_STOP;
                            }
                            playWaiting = null;
                            break;
                        }
                    case "clickimg":
                        {
                            int x, y;
                            if (FindImage(c, o, out x, out y))
                            {
                                PressBtn(o, c.Btn, true, x, y, heldB);
                                if (Sleep(60)) return R_STOP;
                                o.Btn(c.Btn, true, true, x, y); heldB.Remove(c.Btn);
                            }
                            break;
                        }
                }
            }
            return R_OK;
        }

        /// 이미지 검색용 화면: 백그라운드면 대상 창을 직접 캡처, 아니면 화면. 영역(in …)이 있으면 그 부분만.
        Pix CaptureFor(IOut o, Cmd c)
        {
            Pix p = null;
            var region = c.HasRegion ? new Rectangle(c.RX, c.RY, c.RW, c.RH) : Rectangle.Empty;
            Rectangle from, to;
            if (c.HasRegion && FrameNow(out from, out to)) region = WinFrame.Map(from, to, region);
            if (o.Window != IntPtr.Zero)
            {
                p = Vision.CaptureWindow(o.Window);
                if (p != null && c.HasRegion) p = Vision.Crop(p, region);
                if (p != null) return p;
            }
            var screen = SystemInformation.VirtualScreen;
            var r = c.HasRegion ? Rectangle.Intersect(screen, region) : screen;
            if (r.Width <= 0 || r.Height <= 0) return null;
            return CaptureScreenWhenReady(r);
        }

        long blindMs;   // 화면을 못 봐서 기다린 시간 (wait image 의 최대 시간에서 뺌)

        /// 잠금 화면이나 관리자 확인 창이 떠 있으면 Windows 가 화면 캡처를 막음 → 매크로를 끝내지 않고 풀릴 때까지 기다림.
        /// 기다리다 정지하면 null
        Pix CaptureScreenWhenReady(Rectangle r)
        {
            bool waited = false; var sw = Stopwatch.StartNew();
            while (true)
            {
                try
                {
                    var p = Vision.CaptureScreen(r);
                    if (waited) { threadStatus = null; blindMs += sw.ElapsedMilliseconds; }
                    return p;
                }
                catch (System.ComponentModel.Win32Exception) { }
                waited = true;
                threadStatus = "⏸ 일시정지 · 화면을 볼 수 없어요 (잠금 화면 등) — 풀리면 이어서 해요";
                if (Sleep(500)) return null;
            }
        }

        bool FindImage(Cmd c, IOut o, out int x, out int y)
        {
            x = y = 0;
            string path = Path.Combine(runImgDir, c.Name);
            if (!File.Exists(path)) throw new FileNotFoundException("이미지 파일이 없어요: " + c.Name + " (이미지 폴더에서 지워졌거나 이름이 바뀌었어요)");
            var tpl = Vision.Load(path);
            var hay = CaptureFor(o, c);
            return hay != null && Vision.Find(hay, tpl, runImageTol, out x, out y);
        }

        bool Check(Cmd c, IOut o)
        {
            if (c.Cond == "image" || c.Op == "waitimg")
            {
                int x, y; return FindImage(c, o, out x, out y);
            }
            // color
            int px;
            var at = At(c.A, c.B);
            Pix p = o.Window != IntPtr.Zero ? Vision.CaptureWindow(o.Window) : null;
            if (p != null && at.X >= p.OX && at.Y >= p.OY && at.X < p.OX + p.W && at.Y < p.OY + p.H)
                px = p.D[(at.Y - p.OY) * p.W + (at.X - p.OX)];
            else if (SystemInformation.VirtualScreen.Contains(at))
            {
                var one = CaptureScreenWhenReady(new Rectangle(at.X, at.Y, 1, 1));
                if (one == null) return false;
                px = one.D[0];
            }
            else
                return false;   // 화면 밖 좌표 (모니터 구성이 바뀜 등): 색이 안 맞는 걸로 봄
            return Vision.Near(px, c.Rgb, c.Tol);
        }

        void OnPlayEnded()
        {
            UpdateButtons();
            gutter.PlayLine = -1; gutter.Invalidate();
            string ex = errorFromThread; errorFromThread = null;
            int exLine = errorLineFromThread; errorLineFromThread = -1;
            if (ex != null)
            {
                if (playingMacro == Cur) GoToLine(exLine);
                Flash("⚠ 실행 중 오류: " + ex, RedText, 8000);
            }
            else if (userStopped) Flash("■ 멈췄어요", Muted, 2500);
            else if (finishedOk) Flash("✓ 끝났어요", OkText, 3000);
            else Flash("멈췄어요", Muted, 2500);
            if (pendingStart != null)
            {
                var m = pendingStart; pendingStart = null;
                if (!store.Macros.Contains(m)) return;   // 그 사이 지운 매크로
                SelectMacro(m);
                StartPlay(false);
            }
        }
    }
}
