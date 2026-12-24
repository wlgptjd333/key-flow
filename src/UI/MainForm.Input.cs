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
        // ─────────────────────── 키보드/마우스 훅 ───────────────────────
        /// allowLoneModifier: Ctrl / Shift / Alt 만 눌렀다 떼도 그 키 하나로 받음 ('+ 키 누르기' 용. 단축키 칸은 조합만 받음)
        void BeginCapture(bool combo, string hint, Action<int, bool, bool, bool> cb, bool allowLoneModifier = false)
        {
            posMode = null; captureCombo = combo; captureHint = hint; captureCb = cb;
            captureAllowLone = allowLoneModifier; captureLoneMod = -1; Tick();
        }

        /// 키 받기를 그만두고, 눌러 둔 버튼 글자를 원래대로
        void CancelCapture()
        {
            var cb = captureCb;
            if (cb == null) return;
            captureCb = null; captureHint = null; captureLoneMod = -1;
            cb(-1, false, false, false);
        }

        bool captureAllowLone; int captureLoneMod = -1;   // 조합을 기다리는 동안 눌린 수식키 (다른 키 없이 떼면 그 키로 받음)

        // 사람이 직접 누른 수식키만 셈. 매크로가 Shift 를 누르고 있어도 (down Shift) F6 이 Shift+F6 으로 바뀌지 않게
        bool ModCtrl() { return PhysMod(0x11, 0xA2, 0xA3); }
        bool ModShift() { return PhysMod(0x10, 0xA0, 0xA1); }
        bool ModAlt() { return PhysMod(0x12, 0xA4, 0xA5); }
        bool PhysMod(int vk, int left, int right)
        {
            return (phys.Contains(vk) || phys.Contains(left) || phys.Contains(right)) && (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        IntPtr KbProc(int n, IntPtr w, IntPtr l)
        {
            if (n >= 0)
            {
                var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(Native.KBDLLHOOKSTRUCT));
                int msg = w.ToInt32();
                bool down = msg == 0x100 || msg == 0x104;
                bool up = msg == 0x101 || msg == 0x105;
                if ((k.flags & 0x10) == 0) // 매크로가 보낸 입력은 무시
                {
                    int vk = (int)k.vkCode;
                    bool repeat = false;
                    if (down) { repeat = phys.Contains(vk); phys.Add(vk); }
                    else if (up) phys.Remove(vk);
                    try
                    {
                        if (up && captureCb != null && captureAllowLone && vk == captureLoneMod)
                        {
                            // 수식키만 눌렀다 뗌 → 그 키 하나 (예: press Ctrl)
                            var cb = captureCb; captureCb = null; captureHint = null; captureLoneMod = -1;
                            BeginInvoke(new Action(() => { cb(vk, false, false, false); UpdateButtons(); }));
                        }
                        else if (down && !repeat) { if (OnKeyDown(vk, k.time)) return (IntPtr)1; }
                        else if (up && recording) RecKeyUp(vk, k.time);
                    }
                    catch { }
                }
            }
            return Native.CallNextHookEx(kbHook, n, w, l);
        }

        bool OnKeyDown(int vk, uint t)
        {
            bool c = ModCtrl(), s = ModShift(), a = ModAlt();
            if (captureCb != null)
            {
                if (captureCombo && KeyNames.IsModifier(vk))
                {
                    // 조합: 본 키를 기다림. 첫 수식키는 기억해 뒀다가 다른 키 없이 떼면 그 키로 받음
                    if (captureLoneMod < 0 && captureAllowLone) captureLoneMod = vk;
                    else captureLoneMod = int.MinValue;   // 수식키를 두 개 이상 누름 → 혼자 받지 않음
                    return false;
                }
                var cb = captureCb; captureCb = null; captureHint = null;
                int v = vk == 0x1B ? -1 : vk;
                BeginInvoke(new Action(() => { cb(v, c, s, a); UpdateButtons(); }));
                return true;
            }
            if (posMode != null)
            {
                if (vk == 0x1B) { posMode = null; BeginInvoke(new Action(UpdateButtons)); return true; }
                if (hkPos != null && hkPos.Matches(vk, c, s, a))
                {
                    string mode = posMode; posMode = null;
                    Native.POINT p; Native.GetCursorPos(out p);
                    BeginInvoke(new Action(() => OnPositionPicked(mode, p.X, p.Y)));
                    return true;
                }
            }
            if (hkPlay != null && hkPlay.Matches(vk, c, s, a)) { BeginInvoke(new Action(HotkeyPlay)); return true; }
            if (hkRec != null && hkRec.Matches(vk, c, s, a)) { BeginInvoke(new Action(HotkeyRec)); return true; }
            if (!recording)
            {
                foreach (var kv in macroHotkeys)
                {
                    if (kv.Value.Matches(vk, c, s, a))
                    {
                        var mm = kv.Key;
                        BeginInvoke(new Action(() => MacroHotkey(mm)));
                        return true;
                    }
                }
            }
            // 멈추기는 Shift 등을 같이 누르고 있어도 되게
            if (playing && ((hkPlay != null && hkPlay.MatchesWithExtra(vk, c, s, a)) || IsPlayingMacroKey(vk, c, s, a)))
            { BeginInvoke(new Action(StopPlay)); return true; }
            if (recording && hkRec != null && hkRec.MatchesWithExtra(vk, c, s, a)) { BeginInvoke(new Action(StopRec)); return true; }
            if (recording) RecKeyDown(vk, t);
            return false;
        }

        bool IsPlayingMacroKey(int vk, bool c, bool s, bool a)
        {
            foreach (var kv in macroHotkeys)
                if (kv.Key == playingMacro && kv.Value.MatchesWithExtra(vk, c, s, a)) return true;
            return false;
        }

        void OnPositionPicked(string mode, int x, int y)
        {
            UpdateButtons();
            int sx = x, sy = y;   // 색은 실제 화면 자리에서 읽음
            var frame = WinFrame.Find(ed.Text);
            string addFrame = null;
            if (frame != null)
            {
                // 이미 창 기준으로 쓰는 스크립트: 창이 그 뒤로 옮겨졌으면 처음 찍을 때의 좌표로 바꿔서 적음
                string at; Rectangle now;
                if (!FrameAt(x, y, out at, out now) || !string.Equals(at, frame.Text, StringComparison.OrdinalIgnoreCase)) now = Native.ClientBounds(FindTargetWindow(frame.Text, null));
                if (!now.IsEmpty) { var p = WinFrame.Map(now, new Rectangle(frame.RX, frame.RY, frame.RW, frame.RH), x, y); x = p.X; y = p.Y; }
            }
            else
            {
                string proc, err; int el; Rectangle r;
                var prog = ScriptParser.Parse(ed.Text, store.DefaultHold, out err, out el);
                if (prog != null && !WinFrame.UsesPositions(prog) && FrameAt(x, y, out proc, out r)) addFrame = WinFrame.Line(proc, r) + FrameNote;
            }
            Batch(() =>
            {
                if (addFrame != null)
                {
                    int s = ed.SelectionStart, n = ed.SelectionLength;
                    ed.Select(0, 0); ed.SelectedText = addFrame + "\n";
                    ed.Select(s + addFrame.Length + 1, n);
                }
                InsertPosition(mode, x, y, sx, sy);
            });
        }

        const string FrameNote = "   # 창을 옮겨도 이 창 기준으로 클릭해요";

        void InsertPosition(string mode, int x, int y, int sx, int sy)
        {
            if (mode == "click")
            {
                Batch(() => { InsertLine("click " + x + " " + y); InsertLine("wait 100"); });
                Flash("✓ click " + x + " " + y + " 를 넣었어요", OkText, 3000);
            }
            else
            {
                var px = Vision.CaptureScreen(new Rectangle(sx, sy, 1, 1));
                string hex = Hex(px.D[0]);
                WrapBlock("if color " + x + " " + y + " " + hex + " {", null);
                Flash("✓ (" + x + ", " + y + ") 의 색 " + hex + " 일 때만 실행하는 블록을 넣었어요. 안쪽 줄을 바꿔 쓰세요", OkText, 5000);
            }
        }

        IntPtr MsProc(int n, IntPtr w, IntPtr l)
        {
            if (n >= 0 && recording)
            {
                try
                {
                    var m = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(Native.MSLLHOOKSTRUCT));
                    if ((m.flags & 0x01) == 0)
                    {
                        int msg = w.ToInt32(); string btn = null; bool down = false;
                        switch (msg)
                        {
                            case 0x201: btn = "left"; down = true; break;
                            case 0x202: btn = "left"; break;
                            case 0x204: btn = "right"; down = true; break;
                            case 0x205: btn = "right"; break;
                            case 0x207: btn = "middle"; down = true; break;
                            case 0x208: btn = "middle"; break;
                        }
                        if (msg == 0x020A)
                        {
                            int delta = (short)((m.mouseData >> 16) & 0xFFFF);
                            bool overSelf = Visible && WindowState != FormWindowState.Minimized && Bounds.Contains(m.pt.X, m.pt.Y);
                            if (delta != 0 && !overSelf) RecScroll(delta > 0 ? 1 : -1, m.pt.X, m.pt.Y, m.time);
                        }
                        if (btn != null)
                        {
                            if (down)
                            {
                                bool overSelf = Visible && WindowState != FormWindowState.Minimized && Bounds.Contains(m.pt.X, m.pt.Y);
                                if (!overSelf)
                                    RecDown("M" + btn, new RecItem { Mouse = true, Kind = "down", Btn = btn, X = m.pt.X, Y = m.pt.Y }, m.time);
                            }
                            else RecUp("M" + btn, m.time, true, m.pt.X, m.pt.Y);
                        }
                    }
                }
                catch { }
            }
            return Native.CallNextHookEx(msHook, n, w, l);
        }

        // ─────────────────────── 녹화 ───────────────────────
        void HotkeyRec()
        {
            if (playing) { Flash("실행 중에는 녹화할 수 없어요. 먼저 " + store.HotPlay + " 로 멈추세요.", WarnText, 3000); return; }
            if (recording) StopRec(); else if (!managing) StartRec();
        }

        void StartRec()
        {
            if (playing || recording) return;
            posMode = null; CancelCapture();
            rec = new List<RecItem>(); hasLast = false; openIdx.Clear(); openT.Clear();
            recFrameProc = null; recFrameAsked = false;
            recording = true;
            if (store.RecMouse)
            {
                msProc = MsProc;
                msHook = Native.SetWindowsHookEx(14, msProc, Native.GetModuleHandle(null), 0);
            }
            UpdateButtons(); Tick();
            Notify("● 녹화 시작 · " + store.HotRec + " 로 끝내기", RedText);
        }

        static int ElapsedMs(uint now, uint prev) { int d = unchecked((int)(now - prev)); return d < 0 ? 0 : d; }

        void RecAdd(RecItem it, uint t)
        {
            if (hasLast && rec.Count > 0) rec[rec.Count - 1].Delay = Math.Min(60000, ElapsedMs(t, lastT));
            rec.Add(it); lastT = t; hasLast = true;
        }

        string recFrameProc; Rectangle recFrame; bool recFrameAsked;   // 첫 클릭이 들어간 창과 그때 자리

        /// 첫 마우스 입력 때 그 창을 기억 (훅 안에서 오래 걸리지 않게 나중에 확인)
        void RememberRecFrame(int x, int y)
        {
            if (recFrameAsked) return;
            recFrameAsked = true;
            BeginInvoke(new Action(() => { string p; Rectangle r; if (FrameAt(x, y, out p, out r)) { recFrameProc = p; recFrame = r; } }));
        }

        /// 녹화한 클릭이 모두 한 창 안이고 그 창이 그대로면 window 줄. 아니면 "" (화면 좌표 그대로)
        string RecFrameLine(List<RecItem> items)
        {
            if (recFrameProc == null || Native.ClientBounds(FindTargetWindow(recFrameProc, null)) != recFrame) return "";
            foreach (var it in items) if (it.Mouse && !recFrame.Contains(it.X, it.Y)) return "";
            return WinFrame.Line(recFrameProc, recFrame) + FrameNote + "\n";
        }

        void RecDown(string id, RecItem it, uint t)
        {
            if (openIdx.ContainsKey(id)) return;
            if (it.Mouse) RememberRecFrame(it.X, it.Y);
            RecAdd(it, t);
            openIdx[id] = rec.Count - 1; openT[id] = t;
        }

        /// hasPos: 마우스 버튼을 뗀 위치. 누른 곳과 떨어져 있으면 드래그로 보고 그 위치에서 뗌
        void RecUp(string id, uint t, bool hasPos = false, int x = 0, int y = 0)
        {
            int idx;
            if (!openIdx.TryGetValue(id, out idx)) return;
            uint dt = openT[id];
            openIdx.Remove(id); openT.Remove(id);
            var src = rec[idx];
            int ux = hasPos ? x : src.X, uy = hasPos ? y : src.Y;
            bool dragged = src.Mouse && hasPos && (Math.Abs(ux - src.X) > 4 || Math.Abs(uy - src.Y) > 4);
            if (idx == rec.Count - 1 && !dragged) { src.Kind = "tap"; src.Hold = Math.Max(1, ElapsedMs(t, dt)); lastT = t; }
            else RecAdd(new RecItem { Mouse = src.Mouse, Kind = "up", Vk = src.Vk, Btn = src.Btn, X = ux, Y = uy }, t);
        }

        void RecScroll(int dir, int x, int y, uint t)
        {
            RememberRecFrame(x, y);
            if (rec.Count > 0 && hasLast)
            {
                var last = rec[rec.Count - 1];
                if (last.Kind == "scroll" && Math.Sign(last.Clicks) == dir && ElapsedMs(t, lastT) < 400 && Math.Abs(last.X - x) < 40 && Math.Abs(last.Y - y) < 40)
                { last.Clicks += dir; lastT = t; return; }
            }
            RecAdd(new RecItem { Mouse = true, Kind = "scroll", Clicks = dir, X = x, Y = y }, t);
        }

        void RecKeyDown(int vk, uint t)
        {
            RecDown("K" + vk, new RecItem { Kind = "down", Vk = vk }, t);
        }

        void RecKeyUp(int vk, uint t)
        {
            RecUp("K" + vk, t);
        }

        void StopRec()
        {
            if (!recording) return;
            recording = false;
            if (msHook != IntPtr.Zero) { Native.UnhookWindowsHookEx(msHook); msHook = IntPtr.Zero; }

            while (rec.Count > 0)
            {
                var last = rec[rec.Count - 1];
                string id = "K" + last.Vk;
                if (!last.Mouse && last.Kind == "down" && KeyNames.IsModifier(last.Vk) && openIdx.ContainsKey(id) && openIdx[id] == rec.Count - 1)
                { openIdx.Remove(id); openT.Remove(id); rec.RemoveAt(rec.Count - 1); }
                else break;
            }
            uint now = (uint)Environment.TickCount;
            var stillOpen = openIdx.OrderBy(kv => kv.Value).ToList();
            foreach (var kv in stillOpen)
            {
                var src = rec[kv.Value];
                RecAdd(new RecItem { Mouse = src.Mouse, Kind = "up", Vk = src.Vk, Btn = src.Btn, X = src.X, Y = src.Y }, now);
            }
            openIdx.Clear(); openT.Clear();
            if (rec.Count > 0 && stillOpen.Count == 0) rec[rec.Count - 1].Delay = Math.Min(60000, ElapsedMs(now, lastT));

            UpdateButtons();
            if (rec.Count == 0) { Flash("녹화된 입력이 없어요", WarnText, 3000); return; }

            SaveEditorToCur();
            var m = new Macro();
            m.Name = "녹화 " + DateTime.Now.ToString("MM-dd HH:mm:ss");
            m.Infinite = true;
            m.Script = RecToScript(rec);
            store.Macros.Add(m); store.Selected = store.Macros.Count - 1;
            RefreshMacroCombo(); LoadMacroToUi(); MarkDirty();
            Flash("✓ 녹화 완료 → '" + m.Name + "' 에 저장했어요. 글자를 고쳐서 키/시간을 바꿀 수 있어요", OkText, 6000);
        }

        static int Round10(int v) { return Math.Max(10, (int)(Math.Round(v / 10.0) * 10)); }

        string RecToScript(List<RecItem> items)
        {
            var sb = new StringBuilder();
            sb.Append("# 녹화 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + (store.RecMouse ? "  (키 + 마우스)" : "  (키만)") + "\n");
            sb.Append(RecFrameLine(items));
            foreach (var it in items)
            {
                if (!it.Mouse)
                {
                    string nm = KeyNames.Name(it.Vk);
                    if (it.Kind == "tap") sb.Append(it.Hold >= 150 ? "press " + nm + " " + Round10(it.Hold) : "press " + nm).Append('\n');
                    else sb.Append(it.Kind + " " + nm + "\n");
                }
                else
                {
                    string b = it.Btn == "left" ? "" : it.Btn + " ";
                    if (it.Kind == "scroll") sb.Append("scroll " + (it.Clicks > 0 ? "up " : "down ") + Math.Abs(it.Clicks) + " " + it.X + " " + it.Y + "\n");
                    else if (it.Kind == "tap") sb.Append("click " + b + it.X + " " + it.Y + (it.Hold >= 150 ? " " + Round10(it.Hold) : "") + "\n");
                    else sb.Append((it.Kind == "down" ? "mdown " : "mup ") + b + it.X + " " + it.Y + "\n");
                }
                if (it.Delay >= 5) sb.Append("wait " + Round10(it.Delay) + "\n");
            }
            return sb.ToString();
        }

    }
}
