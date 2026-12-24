using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace KeyFlow
{
    // ───────────────────────── 편집기 동작 (화면과 분리, 테스트 대상) ─────────────────────────

    /// 편집기 글자 + 선택 영역
    public class EditState
    {
        public string Text; public int Start, Length;
        public EditState(string text, int start, int length) { Text = text ?? ""; Start = start; Length = length; }
        public int End { get { return Start + Length; } }
    }

    static class EditOps
    {
        public const int IndentSize = 4;
        const string CommentMark = "# ";

        // ── 줄 도우미 ──
        static int LineStartAt(string t, int i) { if (i <= 0) return 0; int p = t.LastIndexOf('\n', Math.Min(i, t.Length) - 1); return p + 1; }
        static int LineEndAt(string t, int i) { int p = t.IndexOf('\n', Math.Min(i, t.Length)); return p < 0 ? t.Length : p; }

        /// 선택이 닿는 줄들: ls = 첫 줄 시작, le = 마지막 줄 끝('\n' 앞). 선택이 다음 줄 맨 앞에서 끝나면 그 줄은 빼요.
        public static void LineRange(string t, int a, int b, out int ls, out int le)
        {
            a = Clamp(a, 0, t.Length); b = Clamp(b, 0, t.Length);
            if (b < a) { int x = a; a = b; b = x; }
            if (b > a && t[b - 1] == '\n') b--;
            ls = LineStartAt(t, a);
            le = LineEndAt(t, Math.Max(a, b));
        }

        static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }

        static string Indent(string line) { int n = 0; while (n < line.Length && line[n] == ' ') n++; return line.Substring(0, n); }

        static bool IsBlank(string line) { return line.Trim().Length == 0; }

        /// 주석이면 주석 기호 뒤의 내용, 아니면 null
        static string Uncommented(string line, out int markAt, out int markLen)
        {
            string ind = Indent(line); string rest = line.Substring(ind.Length);
            markAt = ind.Length; markLen = 0;
            if (rest.StartsWith("#")) markLen = 1;
            else if (rest.StartsWith("//")) markLen = 2;
            else return null;
            if (markLen < rest.Length && rest[markLen] == ' ') markLen++;
            return rest.Substring(markLen);
        }

        public static bool IsCommentLine(string line) { int a, b; return !IsBlank(line) && Uncommented(line, out a, out b) != null; }

        /// 블록 깊이 변화 ({ 는 +1, } 는 -1). 주석과 type 글자 안의 괄호는 세지 않아요.
        public static int BraceDelta(string line)
        {
            string raw = line.Trim();
            if (raw.Length == 0) return 0;
            string first = raw.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)[0];
            if (ScriptParser.Canon(first) == "type") return 0;
            string code = ScriptParser.StripComment(raw);
            int d = 0;
            foreach (char c in code) { if (c == '{') d++; else if (c == '}') d--; }
            return d;
        }

        static bool OpensBlock(string line)
        {
            string code = ScriptParser.StripComment(line).Trim();
            return code.EndsWith("{") && !code.StartsWith("}") && BraceDelta(line) > 0;
        }

        /// 줄 하나만 고르고 그 줄이 블록을 여는 줄(loop … {, if … {)이면 짝인 } 까지. 못 찾으면 그 줄만.
        static int BlockEnd(List<string> lines, int i, bool commented)
        {
            int depth = 0;
            for (int k = i; k < lines.Count; k++)
            {
                string l = lines[k];
                if (commented)
                {
                    if (IsBlank(l)) continue;
                    int a, b; string u = Uncommented(l, out a, out b);
                    if (u == null) return i;
                    l = u;
                }
                depth += BraceDelta(l);
                if (k > i && depth <= 0) return depth == 0 ? k : i;
            }
            return i;
        }

        static List<string> Lines(string s) { return new List<string>(s.Split('\n')); }

        // ── 주석 켜기/끄기 ──
        /// 선택한 줄(없으면 지금 줄)을 # 로 끄거나, 모두 꺼져 있으면 다시 켜요.
        /// 선택 없이 블록을 여는 줄(loop/if)에서 누르면 그 블록 전체를 같이 끄고 켜요.
        public static EditState ToggleComment(EditState s)
        {
            string t = s.Text;
            int ls, le; LineRange(t, s.Start, s.End, out ls, out le);
            var all = Lines(t);
            int first = CountNl(t, 0, ls), last = CountNl(t, 0, le);
            bool caretOnly = s.Length == 0;

            bool allCommented = true, any = false;
            for (int i = first; i <= last; i++) { if (IsBlank(all[i])) continue; any = true; if (!IsCommentLine(all[i])) allCommented = false; }
            if (!any) return null;

            if (caretOnly && first == last)
            {
                if (!allCommented && OpensBlock(all[first])) last = BlockEnd(all, first, false);
                else if (allCommented)
                {
                    int a, b; string u = Uncommented(all[first], out a, out b);
                    if (u != null && OpensBlock(u)) last = BlockEnd(all, first, true);
                }
            }

            int col = int.MaxValue;
            if (!allCommented)
                for (int i = first; i <= last; i++) if (!IsBlank(all[i])) col = Math.Min(col, Indent(all[i]).Length);

            int caretDelta = 0; int caretLineCol = s.Start - ls;
            for (int i = first; i <= last; i++)
            {
                string l = all[i];
                if (IsBlank(l)) continue;
                if (allCommented)
                {
                    int at, len; Uncommented(l, out at, out len);
                    all[i] = l.Substring(0, at) + l.Substring(at + len);
                    if (i == first && caretOnly) caretDelta = caretLineCol > at ? -Math.Min(len, caretLineCol - at) : 0;
                }
                else
                {
                    all[i] = l.Substring(0, col) + CommentMark + l.Substring(col);
                    if (i == first && caretOnly) caretDelta = caretLineCol >= col ? CommentMark.Length : 0;
                }
            }
            string nt = string.Join("\n", all);
            if (caretOnly && last == first) return new EditState(nt, s.Start + caretDelta, 0);
            // 여러 줄: 바뀐 줄 전체를 선택해 둬서 바로 한 번 더 누를 수 있게
            int nle = LineEndAt(nt, LineOffset(nt, last));
            if (caretOnly) return new EditState(nt, Math.Max(ls, s.Start + caretDelta), 0);
            return new EditState(nt, ls, nle - ls);
        }

        static int CountNl(string t, int from, int to) { int n = 0; for (int i = from; i < to && i < t.Length; i++) if (t[i] == '\n') n++; return n; }

        /// 줄 번호(0부터)의 시작 위치
        public static int LineOffset(string t, int line)
        {
            int p = 0;
            for (int i = 0; i < line; i++) { int n = t.IndexOf('\n', p); if (n < 0) return t.Length; p = n + 1; }
            return p;
        }

        /// '고른 줄만 실행' 용 스크립트: 고른 줄(없으면 지금 줄, 블록을 여는 줄이면 블록 전체)만 남기고 나머지는 빈 줄로.
        /// 줄 번호가 그대로라 실행 중인 줄 · 오류 줄 표시가 맞음. 위쪽의 window 줄(좌표 기준)은 남겨 둠. 실행할 게 없으면 null
        public static string OnlySelected(EditState s)
        {
            int ls, le; LineRange(s.Text, s.Start, s.End, out ls, out le);
            var all = Lines(s.Text);
            int first = CountNl(s.Text, 0, ls), last = CountNl(s.Text, 0, le);
            if (first == last && OpensBlock(all[first])) last = BlockEnd(all, first, false);
            bool any = false;
            for (int i = 0; i < all.Count; i++)
            {
                if (i >= first && i <= last) { if (!IsBlank(all[i]) && !IsCommentLine(all[i])) any = true; }
                else if (i > last || !WinFrame.IsFrameLine(all[i])) all[i] = "";
            }
            return any ? string.Join("\n", all) : null;
        }

        /// wait 의 시간(랜덤 대기는 둘 다)을 percent % 로. 줄을 골랐으면 그 줄들만, 아니면 전체.
        /// 이미지 · 색 기다리기의 최대 시간과 꺼진 줄(주석)은 그대로. 바뀐 게 없으면 null
        public static EditState ScaleWaits(EditState s, int percent, out int count)
        {
            count = 0;
            var all = Lines(s.Text); int first = 0, last = all.Count - 1;
            if (s.Length > 0)
            {
                int ls, le; LineRange(s.Text, s.Start, s.End, out ls, out le);
                first = CountNl(s.Text, 0, ls); last = CountNl(s.Text, 0, le);
            }
            for (int i = first; i <= last; i++)
            {
                var m = WaitLine.Match(all[i]);
                if (!m.Success || ScriptParser.Canon(m.Groups[2].Value) != "wait") continue;
                string a = Scale(m.Groups[4].Value, percent), b = m.Groups[6].Success ? Scale(m.Groups[6].Value, percent) : "";
                string nl = m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + a + m.Groups[5].Value + b + m.Groups[7].Value;
                if (nl == all[i]) continue;
                all[i] = nl; count++;
            }
            if (count == 0) return null;
            string nt = string.Join("\n", all);
            if (s.Length == 0) return new EditState(nt, Math.Min(s.Start, nt.Length), 0);
            int start = LineOffset(nt, first);
            return new EditState(nt, start, LineEndAt(nt, LineOffset(nt, last)) - start);
        }

        static readonly Regex WaitLine = new Regex(@"^(\s*)(\S+)(\s+)(\d+)(?:(\s+)(\d+))?(\s*(?:(?:#|//).*)?)$");

        static string Scale(string ms, int percent)
        {
            long v;
            if (!long.TryParse(ms, out v) || v == 0) return ms;
            return Math.Min(int.MaxValue, Math.Max(1, (long)Math.Round(v * percent / 100.0))).ToString();
        }

        // ── 들여쓰기 ──
        /// Tab: 여러 줄을 골랐으면 그 줄들을 한 칸(4칸) 들여쓰고, 아니면 다음 4칸 자리까지 띄어 써요.
        public static EditState IndentOrTab(EditState s)
        {
            string t = s.Text;
            int ls, le; LineRange(t, s.Start, s.End, out ls, out le);
            bool multi = s.Length > 0 && t.IndexOf('\n', s.Start, Math.Min(s.Length, t.Length - s.Start)) >= 0;
            if (!multi)
            {
                int col = s.Start - LineStartAt(t, s.Start);
                string pad = new string(' ', IndentSize - col % IndentSize);
                return new EditState(t.Substring(0, s.Start) + pad + t.Substring(s.End), s.Start + pad.Length, 0);
            }
            var all = Lines(t); int first = CountNl(t, 0, ls), last = CountNl(t, 0, le);
            string padAll = new string(' ', IndentSize);
            for (int i = first; i <= last; i++) if (!IsBlank(all[i])) all[i] = padAll + all[i];
            string nt = string.Join("\n", all);
            int nle = LineEndAt(nt, LineOffset(nt, last));
            return new EditState(nt, ls, nle - ls);
        }

        /// Shift+Tab: 선택한 줄(없으면 지금 줄)을 한 칸 내어써요.
        public static EditState Outdent(EditState s)
        {
            string t = s.Text;
            int ls, le; LineRange(t, s.Start, s.End, out ls, out le);
            var all = Lines(t); int first = CountNl(t, 0, ls), last = CountNl(t, 0, le);
            bool changed = false; int firstRemoved = 0;
            for (int i = first; i <= last; i++)
            {
                int n = Math.Min(IndentSize, Indent(all[i]).Length);
                if (n == 0) continue;
                if (i == first) firstRemoved = n;
                all[i] = all[i].Substring(n); changed = true;
            }
            if (!changed) return null;
            string nt = string.Join("\n", all);
            if (s.Length == 0) return new EditState(nt, Math.Max(ls, s.Start - firstRemoved), 0);
            int nle = LineEndAt(nt, LineOffset(nt, last));
            return new EditState(nt, ls, nle - ls);
        }

        // ── 줄 단위 ──
        /// 지금 줄(또는 선택한 줄들)을 바로 아래에 한 벌 더 만들고, 커서를 복사본으로 옮겨요.
        public static EditState DuplicateLines(EditState s)
        {
            string t = s.Text;
            int ls, le; LineRange(t, s.Start, s.End, out ls, out le);
            string block = t.Substring(ls, le - ls);
            string nt = t.Substring(0, le) + "\n" + block + t.Substring(le);
            int shift = block.Length + 1;
            return new EditState(nt, s.Start + shift, s.Length);
        }

        /// 지금 줄(또는 선택한 줄들)을 지워요.
        public static EditState DeleteLines(EditState s)
        {
            string t = s.Text;
            if (t.Length == 0) return null;
            int ls, le; LineRange(t, s.Start, s.End, out ls, out le);
            int col = s.Start - ls;
            string nt; int lineStart;
            if (le < t.Length) { nt = t.Substring(0, ls) + t.Substring(le + 1); lineStart = ls; }
            else if (ls > 0) { nt = t.Substring(0, ls - 1); lineStart = LineStartAt(nt, ls - 1); }
            else { nt = ""; lineStart = 0; }
            int lineLen = LineEndAt(nt, lineStart) - lineStart;
            return new EditState(nt, lineStart + Math.Min(col, lineLen), 0);
        }

        /// 지금 줄(또는 선택한 줄들)을 한 줄 위/아래로 옮겨요.
        public static EditState MoveLines(EditState s, bool up)
        {
            string t = s.Text;
            int ls, le; LineRange(t, s.Start, s.End, out ls, out le);
            string block = t.Substring(ls, le - ls);
            if (up)
            {
                if (ls == 0) return null;
                int ps = LineStartAt(t, ls - 1);
                string prev = t.Substring(ps, ls - 1 - ps);
                string nt = t.Substring(0, ps) + block + "\n" + prev + t.Substring(le);
                int d = -(prev.Length + 1);
                return new EditState(nt, s.Start + d, s.Length);
            }
            else
            {
                if (le >= t.Length) return null;
                int ne = LineEndAt(t, le + 1);
                string next = t.Substring(le + 1, ne - le - 1);
                string nt = t.Substring(0, ls) + next + "\n" + block + t.Substring(ne);
                int d = next.Length + 1;
                return new EditState(nt, s.Start + d, s.Length);
            }
        }

        /// 지금 줄 아래에 새 줄을 만들고 (들여쓰기 맞춰서) 커서를 거기로.
        public static EditState NewLineBelow(EditState s)
        {
            string t = s.Text;
            int le = LineEndAt(t, s.End);
            string line = t.Substring(LineStartAt(t, s.End), le - LineStartAt(t, s.End));
            string ind = Indent(line); if (OpensBlock(line)) ind += new string(' ', IndentSize);
            string nt = t.Substring(0, le) + "\n" + ind + t.Substring(le);
            return new EditState(nt, le + 1 + ind.Length, 0);
        }

        /// Enter: 윗줄 들여쓰기를 이어받고, { 뒤면 한 칸 더. 닫는 } 가 없으면 만들어 줘요.
        public static EditState SmartEnter(EditState s)
        {
            string t = s.Text;
            int a = Clamp(s.Start, 0, t.Length), b = Clamp(s.End, 0, t.Length);
            int ls = LineStartAt(t, a);
            string before = t.Substring(ls, a - ls);
            int le = LineEndAt(t, b);
            string after = t.Substring(b, le - b);
            string ind = Indent(before);
            bool opens = OpensBlock(before);
            string rest = t.Substring(0, a);
            string tail = t.Substring(b);
            if (!opens)
            {
                // 빈 줄에서 Enter: 앞 공백만 있는 줄이면 그 공백은 남기지 않음
                string ins = "\n" + ind;
                if (before.Trim().Length == 0 && before.Length > 0) { rest = t.Substring(0, ls); ins = "\n" + before; }
                string nt0 = rest + ins + tail;
                return new EditState(nt0, rest.Length + ins.Length, 0);
            }
            string inner = ind + new string(' ', IndentSize);
            string afterTrim = after.TrimStart(' ');
            tail = afterTrim + t.Substring(le);
            bool needClose = afterTrim.Length == 0 && Balance(rest + "\n" + tail) > 0;
            string insert = "\n" + inner;
            if (afterTrim.StartsWith("}") || needClose)
            {
                string close = afterTrim.StartsWith("}") ? "" : "}";
                string nt = rest + insert + "\n" + ind + close + tail;
                return new EditState(nt, rest.Length + insert.Length, 0);
            }
            string nt2 = rest + insert + tail;
            return new EditState(nt2, rest.Length + insert.Length, 0);
        }

        /// 열린 { 가 닫힌 } 보다 몇 개 많은지 (주석 · type 글자는 빼고)
        public static int Balance(string t)
        {
            int d = 0;
            foreach (var l in t.Split('\n')) d += BraceDelta(l);
            return d;
        }

        /// 공백만 있는 줄에서 } 를 치면 한 칸 내어써서 블록 시작과 줄을 맞춰요. 해당 없으면 null.
        public static EditState TypeCloseBrace(EditState s)
        {
            if (s.Length != 0) return null;
            string t = s.Text;
            int ls = LineStartAt(t, s.Start);
            string before = t.Substring(ls, s.Start - ls);
            if (before.Length == 0 || before.Trim().Length != 0) return null;
            int n = Math.Max(0, before.Length - IndentSize);
            // 짝이 되는 블록 시작 줄의 들여쓰기를 찾으면 그걸 씀
            int depth = 0; var lines = Lines(t.Substring(0, ls));
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                depth += BraceDelta(lines[i]);
                if (depth > 0) { n = Indent(lines[i]).Length; break; }
            }
            string ind = new string(' ', n);
            string nt = t.Substring(0, ls) + ind + "}" + t.Substring(s.Start);
            return new EditState(nt, ls + ind.Length + 1, 0);
        }

        // ── 찾기 · 바꾸기 (대소문자 무시) ──
        /// forward: from 이후(포함)의 첫 결과, 아니면 from 앞에서 시작하는 마지막 결과. 끝까지 가면 반대쪽에서 다시.
        public static int FindNext(string t, string q, int from, bool forward)
        {
            if (string.IsNullOrEmpty(q) || string.IsNullOrEmpty(t)) return -1;
            from = Clamp(from, 0, t.Length);
            if (forward)
            {
                int i = t.IndexOf(q, from, StringComparison.OrdinalIgnoreCase);
                return i >= 0 ? i : t.IndexOf(q, 0, StringComparison.OrdinalIgnoreCase);
            }
            int best = -1, last = -1, p = 0;
            while ((p = t.IndexOf(q, p, StringComparison.OrdinalIgnoreCase)) >= 0) { if (p < from) best = p; last = p; p++; }
            return best >= 0 ? best : last;
        }

        public static int CountMatches(string t, string q)
        {
            if (string.IsNullOrEmpty(q) || string.IsNullOrEmpty(t)) return 0;
            int n = 0, i = 0;
            while ((i = t.IndexOf(q, i, StringComparison.OrdinalIgnoreCase)) >= 0) { n++; i += q.Length; }
            return n;
        }

        /// 몇 번째 결과인지 (1부터). 위치가 결과가 아니면 0.
        public static int MatchIndex(string t, string q, int at)
        {
            if (string.IsNullOrEmpty(q)) return 0;
            int n = 0, i = 0;
            while ((i = t.IndexOf(q, i, StringComparison.OrdinalIgnoreCase)) >= 0) { n++; if (i == at) return n; if (i > at) return 0; i += q.Length; }
            return 0;
        }

        public static string ReplaceAll(string t, string q, string r, out int count)
        {
            count = 0;
            if (string.IsNullOrEmpty(q)) return t;
            var sb = new StringBuilder(); int i = 0, p;
            while ((p = t.IndexOf(q, i, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                sb.Append(t, i, p - i).Append(r ?? ""); i = p + q.Length; count++;
            }
            sb.Append(t, i, t.Length - i);
            return sb.ToString();
        }

        // ── 바뀐 부분만 계산 (편집기에서 화면이 튀지 않게 바뀐 곳만 바꾸려고) ──
        public static void Diff(string a, string b, out int start, out int removeLen, out string insert)
        {
            a = a ?? ""; b = b ?? "";
            int p = 0, max = Math.Min(a.Length, b.Length);
            while (p < max && a[p] == b[p]) p++;
            int s = 0;
            while (s < max - p && a[a.Length - 1 - s] == b[b.Length - 1 - s]) s++;
            start = p; removeLen = a.Length - p - s; insert = b.Substring(p, b.Length - p - s);
        }
    }

    // ───────────────────────── 되돌리기 기록 ─────────────────────────
    /// 매크로마다 하나. 연달아 친 글자는 한 번에 되돌려요.
    public class EditHistory
    {
        class Entry { public string Text; public int Start, Length; public int Tick; public bool Typing; public int At; }
        readonly List<Entry> list = new List<Entry>();
        int pos;
        public const int Max = 500;
        public const int MergeMs = 1500;

        public EditHistory(string text) { Reset(text, 0, 0); }

        public void Reset(string text, int start, int length)
        {
            list.Clear(); list.Add(new Entry { Text = text ?? "", Start = start, Length = length, At = -10 }); pos = 0;
        }

        public string Text { get { return list[pos].Text; } }
        public bool CanUndo { get { return pos > 0; } }
        public bool CanRedo { get { return pos < list.Count - 1; } }
        public EditState Current { get { var e = list[pos]; return new EditState(e.Text, e.Start, e.Length); } }

        /// 글자가 바뀐 뒤 부름. merge = 앞의 기록과 합치기 (버튼 하나로 여러 줄을 넣을 때)
        public void Record(string text, int start, int length, int tick, bool merge)
        {
            text = text ?? "";
            var cur = list[pos];
            if (text == cur.Text) { cur.Start = start; cur.Length = length; return; }
            int at, rem; string ins;
            EditOps.Diff(cur.Text, text, out at, out rem, out ins);
            bool typing = rem + ins.Length == 1 && ins != "\n";
            if (list.Count > pos + 1) list.RemoveRange(pos + 1, list.Count - pos - 1);
            bool canMerge = pos > 0 && (merge || (typing && cur.Typing && unchecked(tick - cur.Tick) < MergeMs && Math.Abs(at - cur.At) <= 1));
            if (canMerge)
            {
                cur.Text = text; cur.Start = start; cur.Length = length; cur.Tick = tick; cur.At = at; cur.Typing = typing && cur.Typing;
                return;
            }
            list.Add(new Entry { Text = text, Start = start, Length = length, Tick = tick, Typing = typing, At = at });
            pos = list.Count - 1;
            if (list.Count > Max) { list.RemoveAt(0); pos--; }
        }

        /// 커서만 움직였을 때: 되돌리면 그 자리로 돌아오게
        public void UpdateCaret(int start, int length) { list[pos].Start = start; list[pos].Length = length; }

        public EditState Undo()
        {
            if (!CanUndo) return null;
            var undone = list[pos];
            pos--;
            var e = list[pos];
            // 되돌린 곳이 보이도록 커서를 바뀐 자리 근처로
            int caret = Math.Min(Math.Max(0, undone.At), e.Text.Length);
            return new EditState(e.Text, e.Start == 0 && e.Length == 0 && undone.At > 0 ? caret : e.Start, e.Length);
        }

        public EditState Redo()
        {
            if (!CanRedo) return null;
            pos++;
            var e = list[pos];
            return new EditState(e.Text, e.Start, e.Length);
        }
    }

    // ───────────────────────── 문법 색칠 ─────────────────────────
    public enum Tok { Comment, Flow, Command, Number, File, Text, Word }

    public struct Span
    {
        public int Start, Length; public Tok Kind;
        public Span(int s, int l, Tok k) { Start = s; Length = l; Kind = k; }
    }

    static class Highlighter
    {
        static readonly HashSet<string> Words = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "image", "img", "이미지", "color", "colour", "색", "in", "영역", "not", "안", "left", "right", "middle", "왼쪽", "오른쪽", "가운데" };

        /// 한 줄을 색칠할 조각으로. 아무 색도 없는 부분(키 이름, 괄호)은 빠져요.
        public static List<Span> Line(string line)
        {
            var spans = new List<Span>();
            if (string.IsNullOrEmpty(line)) return spans;
            int i = 0;
            while (i < line.Length && char.IsWhiteSpace(line[i])) i++;
            if (i >= line.Length) return spans;

            // type: 명령 뒤는 모두 글자
            int we = i; while (we < line.Length && !char.IsWhiteSpace(line[we])) we++;
            string first = line.Substring(i, we - i);
            if (ScriptParser.Canon(first) == "type")
            {
                spans.Add(new Span(i, we - i, Tok.Command));
                int ts = we; while (ts < line.Length && char.IsWhiteSpace(line[ts])) ts++;
                if (ts < line.Length) spans.Add(new Span(ts, line.Length - ts, Tok.Text));
                return spans;
            }

            int codeLen = ScriptParser.StripComment(line).Length;
            bool firstTok = true;
            int p = i;
            while (p < codeLen)
            {
                while (p < codeLen && char.IsWhiteSpace(line[p])) p++;
                if (p >= codeLen) break;
                int e = p; while (e < codeLen && !char.IsWhiteSpace(line[e])) e++;
                string w = line.Substring(p, e - p);
                Tok? k = Classify(w, firstTok);
                if (w != "}") firstTok = false;
                if (k.HasValue) spans.Add(new Span(p, e - p, k.Value));
                p = e;
            }
            if (codeLen < line.Length) spans.Add(new Span(codeLen, line.Length - codeLen, Tok.Comment));
            return spans;
        }

        static Tok? Classify(string w, bool first)
        {
            if (w == "{" || w == "}") return null;
            string c = ScriptParser.Canon(w);
            if (c == "loop" || c == "if" || c == "else" || c == "break" || c == "stop") return Tok.Flow;
            if (first && c != null) return Tok.Command;
            if (Words.Contains(w)) return Tok.Flow;
            int n; string tw = w.Trim(',');
            if (int.TryParse(tw, out n)) return Tok.Number;
            if (tw.Length == 6 && IsHex(tw)) return Tok.Number;
            if (tw.Length == 8 && tw.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && IsHex(tw.Substring(2))) return Tok.Number;
            if (w.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || w.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase) || w.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)) return Tok.File;
            return null;
        }

        static bool IsHex(string s)
        {
            bool digitOnly = true;
            foreach (char ch in s)
            {
                bool d = ch >= '0' && ch <= '9';
                bool h = (ch >= 'a' && ch <= 'f') || (ch >= 'A' && ch <= 'F');
                if (!d && !h) return false;
                if (!d) digitOnly = false;
            }
            return !digitOnly || s.Length == 6;
        }
    }

    // ───────────────────────── 편집기 단축키 ─────────────────────────
    public class EditorAction
    {
        public string Id, Label, Default;
        public EditorAction(string id, string label, string def) { Id = id; Label = label; Default = def; }
    }

    static class EditorKeys
    {
        public static readonly EditorAction[] All =
        {
            new EditorAction("comment", "줄 잠시 끄기 / 켜기 (주석)", "Ctrl+/"),
            new EditorAction("undo", "실행 취소", "Ctrl+Z"),
            new EditorAction("redo", "다시 실행", "Ctrl+Y"),
            new EditorAction("duplicate", "줄 복제", "Ctrl+D"),
            new EditorAction("deleteLine", "줄 삭제", "Ctrl+Shift+K"),
            new EditorAction("moveUp", "줄 위로 옮기기", "Alt+Up"),
            new EditorAction("moveDown", "줄 아래로 옮기기", "Alt+Down"),
            new EditorAction("newLine", "아래에 새 줄", "Ctrl+Enter"),
            new EditorAction("find", "찾기", "Ctrl+F"),
            new EditorAction("replace", "찾아 바꾸기", "Ctrl+H"),
            new EditorAction("gotoLine", "줄 번호로 이동", "Ctrl+G"),
            new EditorAction("nextMacro", "다음 매크로로", "Ctrl+Tab"),
            new EditorAction("prevMacro", "이전 매크로로", "Ctrl+Shift+Tab"),
            new EditorAction("save", "지금 저장", "Ctrl+S"),
            new EditorAction("runLines", "고른 줄만 한 번 실행", "Ctrl+R"),
        };

        public static EditorAction ById(string id)
        {
            foreach (var a in All) if (a.Id == id) return a;
            return null;
        }

        /// 사용자가 바꾼 값이 있으면 그것 ("" = 없음), 아니면 기본값
        public static string Get(Dictionary<string, string> custom, string id)
        {
            string v;
            if (custom != null && custom.TryGetValue(id, out v) && v != null) return v;
            var a = ById(id);
            return a == null ? "" : a.Default;
        }

        /// 기본값과 같으면 저장하지 않음 (나중에 기본값이 바뀌어도 따라가게)
        public static void Set(Dictionary<string, string> custom, string id, string value)
        {
            var a = ById(id);
            if (a == null || custom == null) return;
            if (string.Equals(a.Default, value ?? "", StringComparison.OrdinalIgnoreCase)) custom.Remove(id);
            else custom[id] = value ?? "";
        }

        /// 이 키를 쓰는 편집기 동작 (except 는 빼고). 없으면 null
        public static EditorAction Owner(Dictionary<string, string> custom, string hk, string exceptId)
        {
            if (string.IsNullOrEmpty(hk)) return null;
            foreach (var a in All)
                if (a.Id != exceptId && string.Equals(Get(custom, a.Id), hk, StringComparison.OrdinalIgnoreCase)) return a;
            return null;
        }
    }
}
