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
        // ─────────────────────── 에디터 도우미 ───────────────────────
        void InsertLine(string s)
        {
            string t = ed.Text;
            int caret = Math.Min(ed.SelectionStart + ed.SelectionLength, t.Length);
            int lineStart = caret == 0 ? 0 : t.LastIndexOf('\n', caret - 1) + 1;
            int lineEnd = t.IndexOf('\n', caret); if (lineEnd < 0) lineEnd = t.Length;
            string line = t.Substring(lineStart, lineEnd - lineStart);
            string indent = new string(line.TakeWhile(ch => ch == ' ').ToArray());
            if (line.TrimEnd().EndsWith("{")) indent += "    ";
            if (line.Trim().Length == 0)
            {
                ed.Select(lineStart, lineEnd - lineStart);
                ed.SelectedText = indent + s;
            }
            else
            {
                ed.Select(lineEnd, 0);
                ed.SelectedText = "\n" + indent + s;
            }
            ed.Focus();
        }

        /// 선택한 줄을 블록으로 감싸거나, 선택이 없으면 예시 블록을 넣음
        void WrapBlock(string header, string headerWhenWrapping, params string[] sample)
        {
            Batch(() => WrapBlockNow(header, headerWhenWrapping, sample));
        }

        void WrapBlockNow(string header, string headerWhenWrapping, string[] sample)
        {
            string t = ed.Text;
            if (ed.SelectionLength > 0)
            {
                int a = ed.SelectionStart, b = a + ed.SelectionLength;
                int ls = a == 0 ? 0 : t.LastIndexOf('\n', a - 1) + 1;
                int le = t.IndexOf('\n', Math.Max(a, b - 1)); if (le < 0) le = t.Length;
                var lines = t.Substring(ls, le - ls).Split('\n');
                string indent = new string(lines[0].TakeWhile(ch => ch == ' ').ToArray());
                var sb = new StringBuilder();
                sb.Append(indent + (headerWhenWrapping ?? header) + "\n");
                foreach (var l in lines) sb.Append("    " + l + "\n");
                sb.Append(indent + "}");
                ed.Select(ls, le - ls);
                ed.SelectedText = sb.ToString();
            }
            else
            {
                if (sample.Length == 0) sample = new[] { "press E", "wait 100" };
                InsertLine(header);
                foreach (var l in sample) InsertLine(l);
                CloseBlock();
            }
            ed.Focus();
        }

        void CloseBlock()
        {
            string cur = ed.Text; int caret = ed.SelectionStart;
            int lineEnd = cur.IndexOf('\n', caret); if (lineEnd < 0) lineEnd = cur.Length;
            int ls = caret == 0 ? 0 : cur.LastIndexOf('\n', caret - 1) + 1;
            string line = cur.Substring(ls, Math.Max(0, lineEnd - ls));
            string indent = new string(line.TakeWhile(ch => ch == ' ').ToArray());
            string closeIndent = indent.Length >= 4 ? indent.Substring(4) : "";
            ed.Select(lineEnd, 0); ed.SelectedText = "\n" + closeIndent + "}";
        }

        void ReplaceKeys()
        {
            int fromVk, toVk;
            if (!KeyNames.TryParse(tbFrom.Text, out fromVk)) { Flash("바꿀 키 이름을 모르겠어요: " + tbFrom.Text, RedText, 4000); return; }
            if (!KeyNames.TryParse(tbTo.Text, out toVk)) { Flash("새 키 이름을 모르겠어요: " + tbTo.Text, RedText, 4000); return; }
            string toName = KeyNames.Name(toVk);
            var rx = new Regex(@"^(\s*)(\S+)(\s+)(\S+)(.*)$");
            var lines = ed.Text.Split('\n');
            int n = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                var m = rx.Match(lines[i]);
                if (!m.Success) continue;
                string op = ScriptParser.Canon(m.Groups[2].Value);
                if (op != "press" && op != "down" && op != "up") continue;
                var parts = KeyNames.SplitCombo(m.Groups[4].Value);
                bool changed = false;
                for (int k = 0; k < parts.Count; k++)
                {
                    int vk;
                    if (KeyNames.TryParse(parts[k], out vk) && SameKey(vk, fromVk)) { parts[k] = toName; changed = true; }
                }
                if (!changed) continue;
                lines[i] = m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + string.Join("+", parts) + m.Groups[5].Value;
                n++;
            }
            if (n == 0) { Flash(KeyNames.Name(fromVk) + " 키를 쓰는 줄이 없어요", WarnText, 3000); return; }
            string nt = string.Join("\n", lines);
            RunEdit(st => new EditState(nt, Math.Min(st.Start, nt.Length), 0));
            Flash("✓ " + KeyNames.Name(fromVk) + " → " + toName + " 로 " + n + "곳 바꿨어요 (" + DisplayKey(EdKey("undo")) + " 로 되돌리기)", OkText, 4000);
        }

        static bool SameKey(int a, int b)
        {
            Func<int, int> norm = v => (v == 0xA0 || v == 0xA1) ? 0x10 : (v == 0xA2 || v == 0xA3) ? 0x11 : (v == 0xA4 || v == 0xA5) ? 0x12 : v;
            return norm(a) == norm(b);
        }

        void GoToLine(int line)
        {
            if (line < 0) return;
            int ci = ed.GetFirstCharIndexFromLine(line);
            if (ci < 0) return;
            ed.Select(ci, 0); ed.ScrollToCaret(); ed.Focus();
        }

        /// 문법 + 이미지 파일이 있는지까지 확인. 문제가 있으면 null 과 이유, 줄 번호
        List<Cmd> ParseChecked(string text, out string err, out int el)
        {
            var prog = ScriptParser.Parse(text, store.DefaultHold, out err, out el);
            if (prog == null) return null;
            var imgs = new List<Cmd>();
            ScriptParser.CollectImages(prog, imgs);
            foreach (var c in imgs)
                if (!File.Exists(Path.Combine(ImgDir, c.Name))) { err = "이미지 파일이 없어요: " + c.Name + "  ('이미지 캡처' 로 만들기)"; el = c.Line; return null; }
            return prog;
        }

        void CheckScript()
        {
            parseDirty = false;
            string err; int el;
            var prog = ParseChecked(ed.Text, out err, out el);
            errMsg = prog == null ? err : null;
            errLine = prog == null ? el : -1;
            if (gutter.ErrLine != errLine) { gutter.ErrLine = errLine; gutter.Invalidate(); }
        }

        // ─────────────────────── 화면 인식 도구 ───────────────────────
        void CaptureImage()
        {
            if (playing || recording) { Flash("실행/녹화 중에는 캡처할 수 없어요", WarnText, 3000); return; }
            double oldOpacity = Opacity;
            Opacity = 0; Application.DoEvents(); Thread.Sleep(180);
            Bitmap crop = null;
            try
            {
                using (var snip = new SnipForm(Accent, fBig))
                {
                    if (snip.ShowDialog() == DialogResult.OK) crop = snip.Crop();
                }
            }
            finally { Opacity = oldOpacity; Activate(); }
            if (crop == null) return;

            Directory.CreateDirectory(ImgDir);
            int n = 1; while (File.Exists(Path.Combine(ImgDir, "이미지" + n + ".png"))) n++;
            string name = "이미지" + n;
            while (true)
            {
                name = Prompt("이미지 저장", "이름 (띄어쓰기 없이)", Path.GetFileNameWithoutExtension(name));
                if (name == null) { crop.Dispose(); return; }
                name = Regex.Replace(name, @"[\s\\/:*?""<>|#]", "_");
                if (!name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) name += ".png";
                if (!File.Exists(Path.Combine(ImgDir, name))) break;
                // 같은 이름의 이미지를 다른 매크로가 쓰고 있을 수 있으니 덮어쓰기 전에 물어봄
                var ans = MessageBox.Show(this, "'" + name + "' 이미지가 이미 있어요.\n\n덮어쓰면 이 이미지를 쓰는 다른 매크로도 새 이미지로 찾게 돼요. 덮어쓸까요?\n(아니요 = 다른 이름 쓰기)",
                    "이미지 저장", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (ans == DialogResult.Yes) break;
                if (ans == DialogResult.Cancel) { crop.Dispose(); return; }
            }
            crop.Save(Path.Combine(ImgDir, name), ImageFormat.Png);
            crop.Dispose();
            parseDirty = true;

            var m = new ContextMenuStrip();
            m.Items.Add("보일 때까지 기다렸다가 클릭", null, (s, e) => Batch(() => { InsertLine("wait image " + name); InsertLine("click image " + name); }));
            m.Items.Add("보이면 클릭 (없으면 넘어감)", null, (s, e) => InsertLine("click image " + name));
            m.Items.Add("보일 때만 실행  (if image … { })", null, (s, e) => WrapBlock("if image " + name + " {", null));
            m.Items.Add("안 보일 때만 실행  (if not image … { })", null, (s, e) => WrapBlock("if not image " + name + " {", null));
            m.Items.Add("보일 때까지 기다리기만", null, (s, e) => InsertLine("wait image " + name));
            m.Show(Cursor.Position);
            Flash("✓ " + name + " 저장 — 어떻게 쓸지 고르세요", OkText, 4000);
        }

        static string FormatElapsed(TimeSpan t)
        {
            return t.TotalHours >= 1 ? ((int)t.TotalHours) + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00")
                                     : t.Minutes + ":" + t.Seconds.ToString("00");
        }

        static string Hex(int rgb) { return (rgb & 0xFFFFFF).ToString("X6"); }

        // ─────────────────────── 상태 표시 ───────────────────────
        Toast toast;

        /// 다른 창(게임)을 쓰는 중이면 화면 위에도 잠깐 보여 줌. KeyFlow 를 보고 있으면 상태 표시줄로 충분함
        void Notify(string msg, Color c)
        {
            if (!store.ShowToast || !IsHandleCreated) return;
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || Native.ProcessOf(fg) == SelfPid) return;
            if (toast == null) toast = new Toast(fBold, S(14));
            toast.Say(msg, c, Screen.FromHandle(fg).Bounds, Math.Min(4000, 1200 + msg.Length * 50));
        }

        void Flash(string msg, Color c, int ms)
        {
            Notify(msg, c);
            tempMsg = msg; tempColor = c; tempUntil = Environment.TickCount + ms;
            Tick();
        }

        /// 시작 버튼을 누르면 직전에 쓰던 창으로 돌아가서 실행하려고 기억해 둠
        void TrackForeground()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == Handle) return;
            uint pid; Native.GetWindowThreadProcessId(fg, out pid);
            if (pid == SelfPid) return;
            CancelCapture();   // 키를 받다가 다른 창으로 감 → 거기서 치는 키를 가로채지 않게
            if (Native.IsShellWindow(fg)) return;   // 작업 표시줄을 눌러 KeyFlow 로 왔을 때 작업 표시줄에 입력하지 않게
            lastOtherFg = fg;
        }

        void SetStatus(string s, Color c)
        {
            if (s == lastStatus && c == lastStatusColor) return;
            lastStatus = s; lastStatusColor = c;
            lblStatus.Text = s; lblStatus.ForeColor = c;
        }

        void Tick()
        {
            TrackForeground();
            if (dirty && Environment.TickCount - dirtyTick > 700) SaveStore();
            if (hlDirty && !hlBusy && Environment.TickCount - lastEditTick > 120) Highlight(false);
            if (parseDirty && Environment.TickCount - lastEditTick > 250) CheckScript();

            int pl = (playing && playingMacro == Cur) ? playLine : -1;
            if (gutter.PlayLine != pl) { gutter.PlayLine = pl; gutter.Invalidate(); }

            if (playing)
            {
                string ts = threadStatus;
                if (ts != null) SetStatus(ts, WarnText);
                else
                {
                    string rep = playInfinite ? playRep + "번째 (무한 반복)" : playRep + " / " + playCount + "번";
                    string elapsed = playClock == null ? "" : " · " + FormatElapsed(playClock.Elapsed);
                    SetStatus("▶ '" + playingMacro.Name + "' 실행 중" + elapsed + " · " + rep + " · " + (playLine + 1) + "번째 줄 · " + (playWaiting != null ? playWaiting + " 기다리는 중" : playDesc) + " · " + store.HotPlay + " 로 정지", OkText);
                }
            }
            else if (recording)
                SetStatus("● 녹화 중 · 입력 " + rec.Count + "개 · " + (store.RecMouse ? "키 + 마우스 클릭" : "키만") + " · " + store.HotRec + " 로 끝내기", RedText);
            else if (captureCb != null)
                SetStatus(captureHint ?? "키를 누르세요 · Esc = 취소", WarnText);
            else if (posMode == "click")
                SetStatus("클릭할 곳에 마우스를 올리고 " + store.HotPos + " 를 누르세요 · Esc = 취소", WarnText);
            else if (posMode == "color")
                SetStatus("색을 확인할 곳에 마우스를 올리고 " + store.HotPos + " 를 누르세요 · Esc = 취소", WarnText);
            else if (tempMsg != null && Environment.TickCount - tempUntil < 0)
                SetStatus(tempMsg, tempColor);
            else if (errMsg != null)
                SetStatus("⚠ " + (errLine + 1) + "번째 줄: " + errMsg, RedText);
            else
                SetStatus("준비됨 · " + store.HotPlay + " 시작/정지 · " + store.HotRec + " 녹화 · 보낼 곳: " + TargetSummary(), Muted);
        }

        void UpdateButtons()
        {
            if (btnPlay == null) return;
            btnPlay.Text = playing ? "■  정지   " + store.HotPlay : "▶  시작   " + store.HotPlay;
            SetBtnColor(btnPlay, playing ? RedC : GreenC);
            btnPlay.Enabled = !recording;
            btnRec.Text = recording ? "■  녹화 끝   " + store.HotRec : "●  녹화   " + store.HotRec;
            SetBtnColor(btnRec, recording ? RedC : Chip);
            btnRec.ForeColor = recording ? Color.White : RedText;
            btnRec.Enabled = !playing;
            SetBtnColor(btnRecKeys, store.RecMouse ? Chip : Accent);
            SetBtnColor(btnRecMouse, store.RecMouse ? Accent : Chip);
            SetBtnColor(btnInf, Cur.Infinite ? Accent : Chip);
            btnInf.Text = Cur.Infinite ? "∞  무한" : "∞  끔";
            tbCount.ReadOnly = Cur.Infinite;
            countBox.BackColor = Cur.Infinite ? Panel1 : InputC; tbCount.BackColor = countBox.BackColor;
            tbCount.ForeColor = Cur.Infinite ? Muted : TextC;
            btnPos.Text = posMode == "click" ? "마우스 올리고 " + store.HotPos : "+ 클릭 위치 " + store.HotPos;
            SetBtnColor(btnPos, posMode == "click" ? Accent : MouseChip);
            btnColor.Text = posMode == "color" ? "마우스 올리고 " + store.HotPos : "+ 색 찍기 " + store.HotPos;
            SetBtnColor(btnColor, posMode == "color" ? Accent : VisionChip);
            if (captureCb == null || !btnMacroHot.Text.EndsWith("…"))
            {
                btnMacroHot.Text = string.IsNullOrEmpty(Cur.Hotkey) ? "단축키: 없음" : "단축키: " + Cur.Hotkey;
                SetBtnColor(btnMacroHot, Chip);
            }
        }

    }
}
