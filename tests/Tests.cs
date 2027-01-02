using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using System.Windows.Forms;
using KeyFlow;

class LogForm : Form
{
    public List<string> Log = new List<string>();
    public bool NoActivate;
    protected override bool ShowWithoutActivation { get { return NoActivate; } }
    protected override void WndProc(ref Message m)
    {
        int msg = m.Msg;
        if (msg == 0x100 || msg == 0x101)
            Log.Add((msg == 0x100 ? "down " : "up ") + KeyNames.Name(m.WParam.ToInt32()));
        if (msg == 0x102) Log.Add("char " + (char)m.WParam.ToInt32());
        if (msg == 0x20A) Log.Add("wheel " + (short)((m.WParam.ToInt64() >> 16) & 0xFFFF));
        if (msg == 0x201 || msg == 0x202 || msg == 0x204)
        {
            int lp = m.LParam.ToInt32();
            Log.Add("mouse " + msg.ToString("X") + " " + (lp & 0xFFFF) + "," + (lp >> 16));
        }
        base.WndProc(ref m);
    }
}

static class T
{
    static int fails = 0;
    static void Check(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; }

    static void Pump(int ms) { var end = Environment.TickCount + ms; while (Environment.TickCount < end) { Application.DoEvents(); Thread.Sleep(10); } }

    [STAThread]
    static int Main(string[] args)
    {
        Native.SetProcessDPIAware();
        if (args.Length == 2 && args[0] == "listen")
        {
            var lf = new LogForm(); lf.Text = "listener"; lf.ShowInTaskbar = true; lf.NoActivate = true;
            lf.Width = 300; lf.Height = 200; lf.StartPosition = FormStartPosition.Manual; lf.Left = 0; lf.Top = 0;
            var t = new System.Windows.Forms.Timer(); t.Interval = int.Parse(args[1].Split('|')[1]);
            t.Tick += (s, e) => { System.IO.File.WriteAllText(args[1].Split('|')[0], string.Join("\n", lf.Log)); lf.Close(); };
            lf.Shown += (s, e) => t.Start();
            Application.Run(lf);
            return 0;
        }
        bool ci = Array.IndexOf(args, "--ci") >= 0;   // CI: 화면/입력이 필요 없는 테스트만
        string err; int el;

        // ── 파서 ──
        var p = ScriptParser.Parse("# c\npress E\nwait 100\npress F 300\nloop 3 {\n  down W\n  wait 50 80\n  up W\n}\nclick 800 450\nclick right\nrclick 10,20 200\nmove 5 6\n키 Q\n대기 30", 50, out err, out el);
        Check(p != null && p.Count == 10, "basic script parses (" + err + ")");

        string s2 =
            "if image 버튼.png {\n  press E\n} else {\n  press Q\n}\n" +
            "if not image a {\n  break\n}\nelse {\n  stop\n}\n" +
            "wait image x.png 5000\nclick image y.png right\nwait color 10 20 FF8800 3000\n" +
            "if color 1 2 00ff00 20 {\n}\n" +
            "type 안녕 #1 하세요\npress Ctrl+Shift+C\npress Num+ 30   # 주석";
        var q = ScriptParser.Parse(s2, 50, out err, out el);
        Check(q != null, "advanced script parses (" + err + " @" + (el + 1) + ")");
        if (q != null)
        {
            Check(q[0].Op == "if" && q[0].Cond == "image" && q[0].Name == "버튼.png" && q[0].Body.Count == 1 && q[0].Else.Count == 1, "if image / } else {");
            Check(q[1].Op == "if" && q[1].Not && q[1].Name == "a.png" && q[1].Body[0].Op == "break" && q[1].Else[0].Op == "stop", "if not + standalone else + break/stop");
            Check(q[2].Op == "waitimg" && q[2].Timeout == 5000, "wait image timeout");
            Check(q[3].Op == "clickimg" && q[3].Name == "y.png" && q[3].Btn == "right", "click image right");
            Check(q[4].Op == "waitcolor" && q[4].Rgb == 0xFF8800 && q[4].A == 10 && q[4].Timeout == 3000, "wait color");
            Check(q[5].Op == "if" && q[5].Cond == "color" && q[5].Rgb == 0x00FF00 && q[5].Tol == 20, "if color tol");
            Check(q[6].Op == "type" && q[6].Text == "안녕 #1 하세요", "type keeps # text: [" + q[6].Text + "]");
            Check(q[7].Keys.Length == 3 && q[7].Keys[0] == 0x11 && q[7].Keys[1] == 0x10 && q[7].Keys[2] == 'C', "key combo Ctrl+Shift+C");
            Check(q[8].Keys.Length == 1 && q[8].Keys[0] == 0x6B && q[8].A == 30, "Num+ key with hold and trailing comment");
        }
        Check(ScriptParser.Parse("else {\n}", 50, out err, out el) == null, "else without if: " + err);
        Check(ScriptParser.Parse("if image a.png\npress E", 50, out err, out el) == null, "if without brace: " + err);
        Check(ScriptParser.Parse("if color 1 2 GGGGGG {\n}", 50, out err, out el) == null, "bad color: " + err);
        Check(ScriptParser.Parse("press EE", 50, out err, out el) == null && el == 0, "bad key: " + err);
        Check(ScriptParser.Parse("loop 2 {\npress E", 50, out err, out el) == null && el == 0, "unclosed loop: " + err);

        // v1.1: 음수 좌표(왼쪽 모니터), 스크롤, 이미지 검색 영역
        var v11 = ScriptParser.Parse(
            "click -1200 300\nmove -5,-6\nif color -10 20 FF0000 {\n}\n" +
            "scroll down\nscroll up 3\nscroll down 2 800 450\nscroll up 800,450\n" +
            "wait image a.png in 0 0 800 600 3000\nclick image b.png right in -1920 0 0 1080\nif not image c.png in 10 10 200 200 {\n}", 50, out err, out el);
        Check(v11 != null, "v1.1 script parses (" + err + " @" + (el + 1) + ")");
        if (v11 != null)
        {
            Check(v11[0].HasPos && v11[0].A == -1200 && v11[0].B == 300, "negative click coords (left monitor)");
            Check(v11[1].A == -5 && v11[1].B == -6, "negative move coords with comma");
            Check(v11[2].A == -10 && v11[2].Cond == "color", "negative color coords");
            Check(v11[3].Op == "scroll" && v11[3].Count == -1 && !v11[3].HasPos, "scroll down (1)");
            Check(v11[4].Count == 3, "scroll up 3");
            Check(v11[5].Count == -2 && v11[5].HasPos && v11[5].A == 800 && v11[5].B == 450, "scroll down 2 at position");
            Check(v11[6].Count == 1 && v11[6].HasPos && v11[6].A == 800, "scroll up at position (count omitted)");
            Check(v11[7].HasRegion && v11[7].RX == 0 && v11[7].RW == 800 && v11[7].RH == 600 && v11[7].Timeout == 3000, "wait image in region + timeout");
            Check(v11[8].Op == "clickimg" && v11[8].Btn == "right" && v11[8].HasRegion && v11[8].RX == -1920 && v11[8].RW == 1920, "click image right in region");
            Check(v11[9].Not && v11[9].HasRegion && v11[9].RW == 190, "if not image in region");
        }
        Check(ScriptParser.Parse("scroll sideways 3", 50, out err, out el) == null, "bad scroll direction: " + err);
        Check(ScriptParser.Parse("wait image a.png in 0 0 800", 50, out err, out el) == null, "incomplete region: " + err);
        Check(ScriptParser.Parse("click 800 450 -30", 50, out err, out el) == null, "negative hold rejected: " + err);

        // Num+ 처럼 이름에 '+' 가 들어간 키
        {
            var nk = KeyNames.ParseCombo("Ctrl+Num+");
            Check(nk != null && nk.Length == 2 && nk[0] == 0x11 && nk[1] == 0x6B, "combo Ctrl+Num+");
            var hk = Hotkey.Parse("Num+");
            Check(hk != null && hk.Vk == 0x6B && !hk.Ctrl, "hotkey Num+");
            hk = Hotkey.Parse(Hotkey.Format(0x6B, true, false, false));
            Check(hk != null && hk.Vk == 0x6B && hk.Ctrl, "hotkey Ctrl+Num+ round-trips");
            var sp = KeyNames.SplitCombo("Shift+Num+");
            Check(sp.Count == 2 && sp[1] == "Num+", "split Shift+Num+");
        }

        // 멈추기 단축키: 다른 수식키가 눌려 있어도 받음
        {
            var f6 = Hotkey.Parse("F6"); var cf6 = Hotkey.Parse("Ctrl+F6");
            Check(!f6.Matches(0x75, false, true, false) && f6.MatchesWithExtra(0x75, false, true, false), "stop hotkey works while Shift is held");
            Check(f6.MatchesWithExtra(0x75, false, false, false) && !f6.MatchesWithExtra(0x76, false, true, false), "stop hotkey still needs the right key");
            Check(!cf6.MatchesWithExtra(0x75, false, true, false) && cf6.MatchesWithExtra(0x75, true, true, false), "stop hotkey still needs its own Ctrl");
        }

        // 누른 채로 기다리다가 다른 창으로 가면 바로 멈추고, 돌아오면 남은 시간만 이어감 (가짜 시계)
        {
            long now = 0, slept = 0; int pauses = 0; long pausedAt = -1; bool away = false;
            Func<int, bool> sleep = ms => { now += ms; slept += ms; if (slept >= 200 && pauses == 0) away = true; return false; };
            bool stopped = HeldWait.Run(1000, sleep, () => now, () => away, () => { pauses++; pausedAt = slept; now += 60000; away = false; return false; });
            Check(!stopped && pauses == 1 && pausedAt <= 250, "held wait: pauses soon after leaving the window (" + pausedAt + "ms)");
            Check(slept == 1000, "held wait: time away is not counted (" + slept + "ms)");
            away = true;
            Check(HeldWait.Run(1000, ms => { now += ms; return false; }, () => now, () => away, () => true), "held wait: stop while paused ends it");
            Check(HeldWait.Run(1000, ms => true, () => now, () => false, () => false), "held wait: stop while waiting ends it");
            pauses = 0;
            Check(!HeldWait.Run(0, ms => false, () => now, () => true, () => { pauses++; return false; }) && pauses == 0, "held wait: zero returns at once");
        }

        Check(Native.IsShellClass("Shell_TrayWnd") && Native.IsShellClass("Progman") && !Native.IsShellClass("ApplicationFrameWindow") && !Native.IsShellClass("Notepad"), "taskbar and desktop are not macro targets");

        // 창 기준 좌표
        {
            var a = new Rectangle(100, 50, 800, 600);
            Check(WinFrame.Map(a, new Rectangle(300, 20, 800, 600), 500, 350) == new Point(700, 320), "frame: moved window shifts the point");
            Check(WinFrame.Map(a, new Rectangle(0, 0, 1600, 1200), 500, 350) == new Point(800, 600), "frame: resized window keeps the relative spot");
            Check(WinFrame.Map(a, a, 123, 456) == new Point(123, 456), "frame: unmoved window changes nothing");
            Check(WinFrame.Map(a, new Rectangle(-1920, 0, 800, 600), new Rectangle(100, 50, 40, 30)) == new Rectangle(-1920, 0, 40, 30), "frame: region follows to the left monitor");
            var w = ScriptParser.Parse(WinFrame.Line("Genshin Impact", new Rectangle(-10, 5, 1280, 720)) + "   # 메모\nclick 1 2", 50, out err, out el);
            Check(w != null && w[0].Op == "window" && w[0].Text == "Genshin Impact" && w[0].RX == -10 && w[0].RH == 720, "frame: line round-trips with spaces in the name (" + err + ")");
            Check(ScriptParser.Parse("window Roblox 1 2 3", 50, out err, out el) == null && ScriptParser.Parse("window Roblox 1 2 0 5", 50, out err, out el) == null, "frame: bad line is rejected: " + err);
            Check(WinFrame.Find("# window A 1 2 3 4\npress E\nwindow B 1 2 3 4").Text == "B" && WinFrame.Find("press E") == null, "frame: commented line is ignored");
            Check(WinFrame.UsesPositions(ScriptParser.Parse("loop 2 {\nif color 1 2 FF0000 {\n}\n}", 50, out err, out el)) && !WinFrame.UsesPositions(ScriptParser.Parse("click\npress E", 50, out err, out el)), "frame: finds scripts that use positions");
        }

        // 고른 줄만 실행
        {
            string t = "window R 1 2 3 4\npress A\nloop 2 {\n  press B\n}\n# press C\npress D";
            Func<string, string> at = key => EditOps.OnlySelected(new EditState(t, t.IndexOf(key), 0));
            Check(at("press A") == "window R 1 2 3 4\npress A\n\n\n\n\n", "run lines: only this line, same line numbers, keeps window");
            Check(at("loop") == "window R 1 2 3 4\n\nloop 2 {\n  press B\n}\n\n", "run lines: whole block from its first line");
            Check(at("# press C") == null, "run lines: nothing to run on a comment");
            Check(EditOps.OnlySelected(new EditState(t, t.IndexOf("press A"), t.IndexOf("  press B") - t.IndexOf("press A"))) == "window R 1 2 3 4\npress A\nloop 2 {\n\n\n\n", "run lines: selection is taken as is");
        }

        // 대기 시간 한꺼번에 바꾸기
        {
            int n; string t = "press E 300\nwait 100   # 메모\n  wait 100 301\n# wait 100\nwait image a.png 5000\ntype wait 100\n대기 1\nwait 0";
            var r = EditOps.ScaleWaits(new EditState(t, 3, 0), 50, out n);
            Check(n == 2 && r.Text == "press E 300\nwait 50   # 메모\n  wait 50 150\n# wait 100\nwait image a.png 5000\ntype wait 100\n대기 1\nwait 0", "scale waits: only wait times change (" + n + ")");
            r = EditOps.ScaleWaits(new EditState("wait 100\nwait 100\nwait 100", 9, 8), 200, out n);
            Check(n == 1 && r.Text == "wait 100\nwait 200\nwait 100" && r.Start == 9 && r.Length == 8, "scale waits: selection only");
            Check(EditOps.ScaleWaits(new EditState("press E", 0, 0), 50, out n) == null && n == 0, "scale waits: nothing to change");
        }
        Check(new Store().ShowToast, "toast is on by default");

        // 빠뜨리거나 남는 부분은 조용히 무시하지 않고 알려 줌
        foreach (var bad in new[] { "wait image \"버튼.png\"", "click image 버튼|2.png", "if image <버튼> {\n}" })
        {
            List<Cmd> parsed = null; string thrown = null;
            try { parsed = ScriptParser.Parse(bad, 50, out err, out el); } catch (Exception ex) { thrown = ex.GetType().Name; }
            Check(thrown == null && parsed == null && el == 0 && err.Contains("쓸 수 없는 글자"), "image name with a character files can't have: " + (thrown ?? err));
        }
        Check(ScriptParser.Parse("wait image", 50, out err, out el) == null && err.Contains("이미지 이름"), "wait image without name: " + err);
        Check(ScriptParser.Parse("click image", 50, out err, out el) == null && err.Contains("이미지 이름"), "click image without name: " + err);
        Check(ScriptParser.Parse("if image {\n}", 50, out err, out el) == null && err.Contains("이미지 이름"), "if image without name: " + err);
        Check(ScriptParser.Parse("loop 5 times {\n}", 50, out err, out el) == null, "extra word after loop count: " + err);
        Check(ScriptParser.Parse("wait 100 200 300", 50, out err, out el) == null, "too many wait numbers: " + err);
        Check(ScriptParser.Parse("if color 1 2 FF0000 10 x {\n}", 50, out err, out el) == null, "extra word after if color: " + err);
        Check(ScriptParser.Parse("wait color 1 2 FF0000 100 x", 50, out err, out el) == null, "extra word after wait color: " + err);

        // v1.2: 입력 보낼 곳 = 전체 / 특정 프로그램 (실제 포커스를 바꾸지 않고 가짜 창으로 검사)
        {
            IntPtr fakeFg = (IntPtr)1;
            // 창 → 프로세스 id,  프로세스 id → 이름
            var pids = new Dictionary<IntPtr, uint> { { (IntPtr)1, 100 }, { (IntPtr)2, 200 }, { (IntPtr)3, 999 }, { (IntPtr)4, 100 }, { (IntPtr)5, 300 }, { (IntPtr)6, 300 } };
            var names = new Dictionary<uint, string> { { 100, "RobloxPlayerBeta" }, { 200, "chrome" }, { 999, "KeyFlow" }, { 300, "ApplicationFrameHost" } };
            var titles = new Dictionary<IntPtr, string> { { (IntPtr)1, "Roblox" }, { (IntPtr)2, "YouTube" }, { (IntPtr)3, "KeyFlow" }, { (IntPtr)4, "Roblox" }, { (IntPtr)5, "Calculator" }, { (IntPtr)6, "Photos" } };
            Func<string, string, FgOut> make = (targetProc, targetTitle) => new FgOut(targetProc, targetTitle, 999, () => fakeFg, h => pids[h], id => names[id], h => titles[h]);

            var all = make("", "");
            fakeFg = (IntPtr)1; Check(!all.Blocked(), "all: types into the game");
            fakeFg = (IntPtr)2; Check(!all.Blocked(), "all: types into any other app too (global)");
            fakeFg = (IntPtr)3; Check(all.Blocked(), "all: never types into KeyFlow itself");

            var rb = make("RobloxPlayerBeta", "Roblox");
            fakeFg = (IntPtr)2; Check(rb.Blocked() && rb.BlockedReason.Contains("Roblox"), "target: waits while another app is active (" + rb.BlockedReason + ")");
            fakeFg = (IntPtr)1; Check(!rb.Blocked(), "target: runs when the chosen program is active");
            fakeFg = (IntPtr)4; Check(!rb.Blocked(), "target: any window of the same program is fine");
            fakeFg = (IntPtr)2; Check(rb.Blocked(), "target: pauses again when switching away");
            fakeFg = (IntPtr)3; Check(rb.Blocked(), "target: never types into KeyFlow itself");

            var calc = make("ApplicationFrameHost", "Calculator");
            fakeFg = (IntPtr)5; Check(!calc.Blocked(), "store app: matches by title");
            fakeFg = (IntPtr)6; Check(calc.Blocked(), "store app: other store app with same host process is not the target");
        }

        // ── 이미지 찾기 ──
        var rnd = new Random(7);
        using (var hayBmp = new Bitmap(800, 500))
        {
            for (int y = 0; y < 500; y++) for (int x = 0; x < 800; x++) hayBmp.SetPixel(x, y, Color.FromArgb(rnd.Next(256), rnd.Next(256), rnd.Next(256)));
            var tplBmp = hayBmp.Clone(new Rectangle(523, 311, 40, 30), PixelFormat.Format32bppArgb);
            // 약간 색을 바꿔서 허용 오차 테스트
            using (var tplNoisy = new Bitmap(tplBmp))
            {
                for (int y = 0; y < 30; y++) for (int x = 0; x < 40; x++) { var c = tplNoisy.GetPixel(x, y); tplNoisy.SetPixel(x, y, Color.FromArgb(Math.Min(255, c.R + 6), c.G, Math.Max(0, c.B - 6))); }
                tplNoisy.Save("tpl_test.png", ImageFormat.Png);
            }
            var hay = Vision.FromBitmap(hayBmp, 100, 200);
            var tpl = Vision.Load(System.IO.Path.GetFullPath("tpl_test.png"));
            int cx, cy;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool found = Vision.Find(hay, tpl, 30, out cx, out cy);
            Check(found && cx == 100 + 523 + 20 && cy == 200 + 311 + 15, "image found at right spot (" + cx + "," + cy + ") in " + sw.ElapsedMilliseconds + "ms");
            Check(!Vision.Find(hay, tpl, 2, out cx, out cy), "strict tolerance rejects noisy template");

            // 마지막 위치를 먼저 보는 빠른 경로: 같은 화면을 다시 찾으면 거의 즉시
            Vision.Find(hay, tpl, 30, out cx, out cy);
            sw.Restart();
            for (int i = 0; i < 20; i++) Vision.Find(hay, tpl, 30, out cx, out cy);
            Check(cx == 643 && sw.ElapsedMilliseconds < 20, "repeat search uses last-hit fast path (20 searches in " + sw.ElapsedMilliseconds + "ms)");

            // 영역 자르기: 영역 안이면 찾고, 영역 밖이면 못 찾음
            var inside = Vision.Crop(hay, new Rectangle(600, 480, 120, 80));
            var outside = Vision.Crop(hay, new Rectangle(100, 200, 300, 200));
            Check(inside != null && Vision.Find(inside, tpl, 30, out cx, out cy) && cx == 643 && cy == 526, "search inside region finds it");
            Check(outside != null && !Vision.Find(outside, tpl, 30, out cx, out cy), "search outside region does not");
            Check(Vision.Crop(hay, new Rectangle(5000, 5000, 10, 10)) == null, "region off-screen gives null");
            tplBmp.Dispose();
        }
        // ── 저장 파일: 안전하게 쓰기 / 깨진 파일 감지 ──
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "KeyFlowStoreTest_" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                string path = System.IO.Path.Combine(dir, "KeyFlow.json");
                string e1;
                Check(StoreFile.Read(path, out e1) == null && e1 == null, "store: missing file is not an error");

                var st = new Store();
                st.Macros.Add(new Macro { Name = "게임 매크로", Script = "press E\nwait 100\n", Hotkey = "F2" });
                StoreFile.Write(path, StoreFile.Serialize(st));
                st.Macros[0].Name = "바뀐 이름";
                StoreFile.Write(path, StoreFile.Serialize(st));   // 이미 있는 파일 덮어쓰기
                var back = StoreFile.Read(path, out e1);
                Check(back != null && back.Macros.Count == 1 && back.Macros[0].Name == "바뀐 이름" && back.Macros[0].Script == "press E\nwait 100\n", "store: write then read round-trips (" + e1 + ")");
                Check(!System.IO.File.Exists(path + ".tmp"), "store: no temp file left behind");

                System.IO.File.WriteAllText(path, "{\"Macros\":[{\"Name\":\"반쯤 저장");
                Check(StoreFile.Read(path, out e1) == null && e1 != null, "store: truncated file is reported as broken");
                System.IO.File.WriteAllText(path, "");
                Check(StoreFile.Read(path, out e1) == null && e1 != null, "store: empty file is reported as broken");
                bool busy;
                StoreFile.Read(path, out e1, out busy);
                Check(!busy, "store: broken content is not reported as busy");
                StoreFile.Write(path, StoreFile.Serialize(st));
                using (new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.ReadWrite, System.IO.FileShare.None))
                {
                    Check(StoreFile.Read(path, out e1, out busy) == null && busy, "store: locked file is reported as busy, not broken");
                    bool threw = false;
                    try { StoreFile.Write(path, "{}"); } catch { threw = true; }
                    Check(threw, "store: writing a locked file fails instead of pretending");
                }
                Check(StoreFile.Read(path, out e1) != null, "store: locked file keeps its content");
                Check(StoreFile.CanWriteFolder(dir) && System.IO.Directory.GetFiles(dir, "*write-test*").Length == 0, "store: folder write check leaves nothing behind");
                Check(!StoreFile.CanWriteFolder(System.IO.Path.Combine(dir, "none")), "store: missing folder is not writable");
                string older = System.IO.Path.Combine(dir, "older.json"), missing = System.IO.Path.Combine(dir, "missing.json");
                System.IO.File.WriteAllText(older, "{}"); System.IO.File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddDays(-1));
                var order = StoreFile.NewestFirst(missing, older, path);
                Check(order[0] == path && order[1] == older && order[2] == missing, "store: newest file is read first");
                var big = new Store();
                big.Macros.Add(new Macro { Name = "긴 녹화", Script = new string('a', 3000000) });
                StoreFile.Write(path, StoreFile.Serialize(big));
                var bigBack = StoreFile.Read(path, out e1);
                Check(bigBack != null && bigBack.Macros[0].Script.Length == 3000000, "store: very long recording saves and loads (" + e1 + ")");
                string bak = StoreFile.Backup(path);
                Check(bak != null && System.IO.File.Exists(bak), "store: broken file is backed up");
            }
            finally { try { System.IO.Directory.Delete(dir, true); } catch { } }
        }
        // ── UWP(ApplicationFrameHost) 긴 창 제목 매칭 (전체 + 예전 40자 잘림 저장값) ──
        {
            string longTitle = "Very Long Store App Window Title That Exceeds Forty Characters Easily";
            string truncTitle = longTitle.Substring(0, 40) + "…";
            var fgExact = new FgOut("ApplicationFrameHost", longTitle, 1, () => (IntPtr)99, h => 2u, pid => "ApplicationFrameHost", h => longTitle);
            Check(!fgExact.Blocked(), "fgout: UWP full long title matches");
            var fgLegacy = new FgOut("ApplicationFrameHost", truncTitle, 1, () => (IntPtr)99, h => 2u, pid => "ApplicationFrameHost", h => longTitle);
            Check(!fgLegacy.Blocked(), "fgout: UWP legacy truncated title matches");
            var fgOther = new FgOut("ApplicationFrameHost", truncTitle, 1, () => (IntPtr)99, h => 2u, pid => "ApplicationFrameHost", h => "Different App");
            Check(fgOther.Blocked(), "fgout: UWP different title stays blocked");
        }

        // ── 편집기 (주석, 들여쓰기, 줄 옮기기, 찾기, 되돌리기, 색칠, 단축키) ──
        EditorTests.Run(Check);

        if (ci)
        {
            Console.WriteLine(fails == 0 ? "ALL PASSED (CI)" : fails + " FAILED");
            return fails;
        }

        // 실제 화면 캡처 속도
        {
            Vision.CaptureScreen(SystemInformation.VirtualScreen);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var scr = Vision.CaptureScreen(SystemInformation.VirtualScreen);
            long capMs = sw.ElapsedMilliseconds;
            var tpl = Vision.Load(System.IO.Path.GetFullPath("tpl_test.png"));
            int cx, cy; sw.Restart();
            Vision.Find(scr, tpl, 30, out cx, out cy);
            Console.WriteLine("  full-screen " + scr.W + "x" + scr.H + ": capture " + capMs + "ms, search " + sw.ElapsedMilliseconds + "ms");
        }

        // ── 백그라운드 입력: 다른 프로세스의 창에만 들어가고, 지금 쓰는 창(포커스)은 그대로인지 ──
        IntPtr fgBefore = Native.GetForegroundWindow();
        string logPath = System.IO.Path.GetFullPath("bg_log.txt");
        if (System.IO.File.Exists(logPath)) System.IO.File.Delete(logPath);
        var psi = new System.Diagnostics.ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "listen \"" + logPath + "|2500\"");
        psi.UseShellExecute = false; psi.CreateNoWindow = true;
        var proc = System.Diagnostics.Process.Start(psi);
        IntPtr targetH = IntPtr.Zero;
        for (int i = 0; i < 50 && targetH == IntPtr.Zero; i++)
        {
            Thread.Sleep(100);
            Native.EnumWindows((h, l) => { if (Native.WindowTitle(h) == "listener") { uint pid; Native.GetWindowThreadProcessId(h, out pid); if (pid == proc.Id) targetH = h; } return true; }, IntPtr.Zero);
        }
        if (targetH != IntPtr.Zero)
        {
            var bg = new BgOut(targetH, "test");
            for (int i = 0; i < 3; i++) { bg.Key(0x7C, false); bg.Key(0x7C, true); }
            bg.Type("hi");
            Thread.Sleep(200);
            bool focusUnchanged = Native.GetForegroundWindow() == fgBefore;
            proc.WaitForExit(8000);
            string tl = System.IO.File.Exists(logPath) ? System.IO.File.ReadAllText(logPath).Replace("\n", " ") : "";
            Console.WriteLine("  target log: " + tl);
            int got = 0; int idx = -1; while ((idx = tl.IndexOf("down F13", idx + 1)) >= 0) got++;
            Check(got == 3, "background: target window got all 3 key presses (" + got + ")");
            Check(tl.Contains("char h") && tl.Contains("char i"), "background: typed text delivered");
            Check(focusUnchanged, "background: the window you are using kept focus");
        }
        else Console.WriteLine("SKIP background test (window setup failed)");
        if (!proc.HasExited) proc.Kill();

        Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
        return fails;
    }
}
