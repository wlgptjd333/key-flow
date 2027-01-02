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
    // ───────────────────────── 스크립트 ─────────────────────────
    public class Cmd
    {
        public string Op;
        public int Line;
        public int[] Keys;
        public int A, B, C;
        public string Btn;
        public bool HasPos;
        public int Count;
        public List<Cmd> Body;
        public List<Cmd> Else;
        public string Cond;     // image | color
        public bool Not;
        public string Name;     // 이미지 파일 이름
        public int Rgb;
        public int Tol;
        public int Timeout;
        public string Text;
        public bool HasRegion;          // 이미지 검색 영역 (in x1 y1 x2 y2)
        public int RX, RY, RW, RH;      // window 줄에서는 좌표를 찍을 때의 창 자리
    }

    static class ScriptParser
    {
        class Frame { public Cmd Owner; public List<Cmd> Parent; public int Line; public bool InElse; }

        public static string Canon(string w)
        {
            switch (w.ToLowerInvariant())
            {
                case "press": case "key": case "tap": case "send": case "키": case "누르기": return "press";
                case "down": case "hold": case "keydown": case "누름": return "down";
                case "up": case "release": case "keyup": case "떼기": case "뗌": return "up";
                case "wait": case "sleep": case "delay": case "대기": case "기다리기": return "wait";
                case "click": case "클릭": return "click";
                case "rclick": case "우클릭": return "rclick";
                case "mdown": return "mdown";
                case "mup": return "mup";
                case "move": case "이동": return "move";
                case "loop": case "repeat": case "반복": return "loop";
                case "if": case "만약": return "if";
                case "else": case "아니면": return "else";
                case "break": case "빠져나가기": return "break";
                case "stop": case "종료": case "끝": return "stop";
                case "type": case "글자": case "입력": return "type";
                case "window": case "창": return "window";
                case "scroll": case "wheel": case "스크롤": case "휠": return "scroll";
            }
            return null;
        }

        static int ScrollDir(string w)
        {
            switch (w.ToLowerInvariant())
            {
                case "up": case "위": return 1;
                case "down": case "아래": return -1;
            }
            return 0;
        }

        static string BtnWord(string w)
        {
            switch (w.ToLowerInvariant())
            {
                case "left": case "왼쪽": return "left";
                case "right": case "오른쪽": return "right";
                case "middle": case "가운데": return "middle";
            }
            return null;
        }

        static bool IsImageWord(string w) { w = w.ToLowerInvariant(); return w == "image" || w == "이미지" || w == "img"; }
        static bool IsColorWord(string w) { w = w.ToLowerInvariant(); return w == "color" || w == "색" || w == "colour"; }

        static bool TryNum(string s, out int n) { return int.TryParse(s.Trim(','), out n) && n >= 0; }

        /// 화면 좌표: 주 모니터 왼쪽/위에 있는 모니터는 음수가 될 수 있음
        static bool TryCoord(string s, out int n) { return int.TryParse(s.Trim(','), out n) && n > -100000 && n < 100000; }

        static bool IsRegionWord(string w) { w = w.ToLowerInvariant(); return w == "in" || w == "영역"; }

        /// 이미지 명령 뒤의 옵션: in x1 y1 x2 y2 (검색 영역), 숫자 (최대 대기 ms), left/right (클릭 버튼)
        static string ParseImageOptions(string[] tok, int k, Cmd c, bool allowTimeout, bool allowBtn)
        {
            while (k < tok.Length)
            {
                if (IsRegionWord(tok[k]))
                {
                    int x1, y1, x2, y2;
                    if (k + 4 > tok.Length - 1) return "영역은 in x1 y1 x2 y2 처럼 써요 (예: in 0 0 800 600)";
                    if (!TryCoord(tok[k + 1], out x1) || !TryCoord(tok[k + 2], out y1) || !TryCoord(tok[k + 3], out x2) || !TryCoord(tok[k + 4], out y2))
                        return "영역은 in x1 y1 x2 y2 처럼 써요 (예: in 0 0 800 600)";
                    c.HasRegion = true;
                    c.RX = Math.Min(x1, x2); c.RY = Math.Min(y1, y2);
                    c.RW = Math.Abs(x2 - x1); c.RH = Math.Abs(y2 - y1);
                    if (c.RW < 2 || c.RH < 2) return "검색 영역이 너무 작아요";
                    k += 5;
                    continue;
                }
                if (allowBtn && BtnWord(tok[k]) != null) { c.Btn = BtnWord(tok[k]); k++; continue; }
                int n;
                if (allowTimeout && TryNum(tok[k], out n)) { c.Timeout = n; k++; continue; }
                return "이해할 수 없는 부분이에요: " + tok[k];
            }
            return null;
        }

        static bool TryHex(string s, out int rgb)
        {
            s = s.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);
            rgb = 0;
            if (s.Length != 6) return false;
            try { rgb = Convert.ToInt32(s, 16); return true; } catch { return false; }
        }

        static string ImgName(string s)
        {
            if (Path.GetExtension(s).Length == 0) s += ".png";
            return s;
        }

        /// 파일 이름에 못 쓰는 글자가 있으면 안내, 없으면 null.
        /// 그대로 두면 Path 함수가 예외를 던져서, 글자를 치는 도중에 오류 창이 뜸 (예: wait image "버튼.png")
        static string BadImgName(string s)
        {
            int k = s.IndexOfAny(new[] { '"', '<', '>', '|', '*', '?' });
            return k < 0 ? null : "이미지 이름에 쓸 수 없는 글자가 있어요: " + s[k] + "  (따옴표 없이 wait image 버튼.png 처럼 써요)";
        }

        static List<Cmd> Fail(string msg, int line, out string err, out int errLine)
        {
            err = msg; errLine = line; return null;
        }

        /// '#' 와 '//' 는 줄 처음이나 띄어쓰기 뒤에 올 때만 주석
        public static string StripComment(string ln)
        {
            for (int i = 0; i < ln.Length; i++)
            {
                bool start = i == 0 || char.IsWhiteSpace(ln[i - 1]);
                if (!start) continue;
                if (ln[i] == '#') return ln.Substring(0, i);
                if (ln[i] == '/' && i + 1 < ln.Length && ln[i + 1] == '/') return ln.Substring(0, i);
            }
            return ln;
        }

        static readonly char[] WS = { ' ', '\t' };

        public static List<Cmd> Parse(string text, int defHold, out string err, out int errLine)
        {
            err = null; errLine = -1;
            var root = new List<Cmd>();
            var stack = new Stack<Frame>();
            var cur = root;
            Cmd lastClosedIf = null; Frame lastClosedFrame = null;
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

            for (int i = 0; i < lines.Length; i++)
            {
                string raw = lines[i].Trim();
                if (raw.Length == 0) continue;

                // type 은 줄 끝까지 그대로 (주석 처리 안 함)
                var firstWord = raw.Split(WS, StringSplitOptions.RemoveEmptyEntries)[0];
                if (Canon(firstWord) == "type")
                {
                    string t = raw.Substring(firstWord.Length).Trim();
                    if (t.Length == 0) return Fail("type 뒤에 입력할 글자를 써요 (예: type 안녕하세요)", i, out err, out errLine);
                    cur.Add(new Cmd { Op = "type", Line = i, Text = t });
                    lastClosedIf = null;
                    continue;
                }

                string ln = StripComment(raw).Trim();
                if (ln.Length == 0) continue;

                // } 와 } else {
                if (ln.StartsWith("}"))
                {
                    if (stack.Count == 0) return Fail("'}' 의 짝인 '{' 가 없어요", i, out err, out errLine);
                    var fr = stack.Pop();
                    cur = fr.Parent;
                    string rest = ln.Substring(1).Trim();
                    if (rest.Length == 0)
                    {
                        lastClosedIf = (fr.Owner.Op == "if" && !fr.InElse) ? fr.Owner : null;
                        lastClosedFrame = fr;
                        continue;
                    }
                    var rt = rest.TrimEnd('{').Trim();
                    if (Canon(rt) == "else" && rest.EndsWith("{"))
                    {
                        if (fr.Owner.Op != "if" || fr.InElse) return Fail("else 는 if 블록 뒤에만 써요", i, out err, out errLine);
                        fr.Owner.Else = new List<Cmd>();
                        stack.Push(new Frame { Owner = fr.Owner, Parent = fr.Parent, Line = i, InElse = true });
                        cur = fr.Owner.Else;
                        lastClosedIf = null;
                        continue;
                    }
                    return Fail("'}' 뒤에는 else { 만 올 수 있어요", i, out err, out errLine);
                }

                bool opens = false;
                if (ln.EndsWith("{")) { opens = true; ln = ln.Substring(0, ln.Length - 1).Trim(); }
                var first = ln.Split(WS, StringSplitOptions.RemoveEmptyEntries);
                if (first.Length == 0) return Fail("'{' 앞에 loop 나 if 가 필요해요", i, out err, out errLine);
                string op = Canon(first[0]);
                if (op == null) return Fail("모르는 명령어예요: " + first[0], i, out err, out errLine);

                if (op == "else")
                {
                    if (lastClosedIf == null || !opens) return Fail("else { 는 if 블록의 } 바로 다음에 써요", i, out err, out errLine);
                    lastClosedIf.Else = new List<Cmd>();
                    stack.Push(new Frame { Owner = lastClosedIf, Parent = lastClosedFrame.Parent, Line = i, InElse = true });
                    cur = lastClosedIf.Else;
                    lastClosedIf = null;
                    continue;
                }
                lastClosedIf = null;

                if (op == "click" || op == "rclick" || op == "mdown" || op == "mup" || op == "move" || op == "scroll") ln = ln.Replace(',', ' ');
                var tok = ln.Split(WS, StringSplitOptions.RemoveEmptyEntries);
                if (opens && op != "loop" && op != "if") return Fail("'{' 는 loop / if 뒤에만 써요", i, out err, out errLine);

                var c = new Cmd(); c.Op = op; c.Line = i;
                switch (op)
                {
                    case "press":
                    case "down":
                    case "up":
                        {
                            if (tok.Length < 2) return Fail("키 이름이 필요해요 (예: " + op + " E)", i, out err, out errLine);
                            c.Keys = KeyNames.ParseCombo(tok[1]);
                            if (c.Keys == null) return Fail("모르는 키 이름이에요: " + tok[1], i, out err, out errLine);
                            c.A = defHold;
                            if (op == "press" && tok.Length >= 3)
                            {
                                if (!TryNum(tok[2], out c.A)) return Fail("누르는 시간은 숫자(ms)로 써요 (예: press E 300)", i, out err, out errLine);
                            }
                            if (tok.Length > (op == "press" ? 3 : 2)) return Fail("한 줄에 키 하나만 써요 (조합은 Ctrl+C 처럼 붙여 써요)", i, out err, out errLine);
                            break;
                        }
                    case "wait":
                        {
                            if (tok.Length == 2 && IsImageWord(tok[1])) return Fail("이미지 이름을 써요 (예: wait image 버튼.png)", i, out err, out errLine);
                            if (tok.Length >= 3 && IsImageWord(tok[1]))
                            {
                                string bad = BadImgName(tok[2]);
                                if (bad != null) return Fail(bad, i, out err, out errLine);
                                c.Op = "waitimg"; c.Name = ImgName(tok[2]);
                                string oe = ParseImageOptions(tok, 3, c, true, false);
                                if (oe != null) return Fail(oe, i, out err, out errLine);
                                break;
                            }
                            if (tok.Length >= 2 && IsColorWord(tok[1]))
                            {
                                c.Op = "waitcolor"; c.Tol = 12;
                                if (tok.Length < 5 || !TryCoord(tok[2], out c.A) || !TryCoord(tok[3], out c.B) || !TryHex(tok[4], out c.Rgb))
                                    return Fail("wait color x y 색코드 (예: wait color 800 450 FF8800)", i, out err, out errLine);
                                if (tok.Length >= 6 && !TryNum(tok[5], out c.Timeout)) return Fail("최대 기다릴 시간(ms)은 숫자로 써요", i, out err, out errLine);
                                if (tok.Length > 6) return Fail("이해할 수 없는 부분이에요: " + tok[6], i, out err, out errLine);
                                break;
                            }
                            if (tok.Length < 2 || !TryNum(tok[1], out c.A)) return Fail("wait 뒤에 시간(ms)을 써요 (예: wait 100)", i, out err, out errLine);
                            if (tok.Length > 3) return Fail("랜덤 대기는 wait 최소 최대 (예: wait 100 300)", i, out err, out errLine);
                            c.B = c.A;
                            if (tok.Length >= 3)
                            {
                                if (!TryNum(tok[2], out c.B)) return Fail("랜덤 대기는 wait 최소 최대 (예: wait 100 300)", i, out err, out errLine);
                                if (c.B < c.A) { int t = c.A; c.A = c.B; c.B = t; }
                            }
                            break;
                        }
                    case "click":
                    case "rclick":
                    case "mdown":
                    case "mup":
                        {
                            c.Btn = op == "rclick" ? "right" : "left";
                            int k = 1;
                            if (tok.Length > k && BtnWord(tok[k]) != null) { c.Btn = BtnWord(tok[k]); k++; }
                            if (op != "mdown" && op != "mup" && tok.Length == k + 1 && IsImageWord(tok[k])) return Fail("이미지 이름을 써요 (예: click image 버튼.png)", i, out err, out errLine);
                            if (op != "mdown" && op != "mup" && tok.Length > k + 1 && IsImageWord(tok[k]))
                            {
                                if (op == "rclick") c.Btn = "right";
                                string bad = BadImgName(tok[k + 1]);
                                if (bad != null) return Fail(bad, i, out err, out errLine);
                                c.Op = "clickimg"; c.Name = ImgName(tok[k + 1]);
                                string oe = ParseImageOptions(tok, k + 2, c, false, true);
                                if (oe != null) return Fail(oe, i, out err, out errLine);
                                break;
                            }
                            var nums = new List<int>();
                            for (; k < tok.Length; k++)
                            {
                                int n;
                                if (!TryCoord(tok[k], out n)) return Fail("숫자가 아니에요: " + tok[k], i, out err, out errLine);
                                nums.Add(n);
                            }
                            if (op == "rclick") c.Op = "click";
                            c.C = 60;   // 기본 클릭 누름 시간: 게임이 프레임 사이에 놓치지 않게 여유 있게
                            if (nums.Count == 1)
                            {
                                if (c.Op != "click") return Fail("위치는 x y 두 숫자로 써요", i, out err, out errLine);
                                if (nums[0] < 0) return Fail("누르는 시간은 0 이상이에요", i, out err, out errLine);
                                c.C = nums[0];
                            }
                            else if (nums.Count == 2) { c.HasPos = true; c.A = nums[0]; c.B = nums[1]; }
                            else if (nums.Count == 3 && c.Op == "click")
                            {
                                if (nums[2] < 0) return Fail("누르는 시간은 0 이상이에요", i, out err, out errLine);
                                c.HasPos = true; c.A = nums[0]; c.B = nums[1]; c.C = nums[2];
                            }
                            else if (nums.Count > 2) return Fail("숫자가 너무 많아요 (예: click 800 450)", i, out err, out errLine);
                            break;
                        }
                    case "move":
                        {
                            if (tok.Length != 3 || !TryCoord(tok[1], out c.A) || !TryCoord(tok[2], out c.B))
                                return Fail("move 뒤에 x y 를 써요 (예: move 800 450)", i, out err, out errLine);
                            break;
                        }
                    case "scroll":
                        {
                            int dir = tok.Length >= 2 ? ScrollDir(tok[1]) : 0;
                            if (dir == 0) return Fail("scroll up 또는 scroll down 으로 써요 (예: scroll down 3)", i, out err, out errLine);
                            int n = 1, k = 2;
                            if (tok.Length > k && tok.Length != k + 2) { if (!TryNum(tok[k], out n) || n == 0) return Fail("스크롤 칸 수는 1 이상의 숫자예요", i, out err, out errLine); k++; }
                            if (tok.Length == k + 2)
                            {
                                if (!TryCoord(tok[k], out c.A) || !TryCoord(tok[k + 1], out c.B)) return Fail("위치는 x y 두 숫자로 써요", i, out err, out errLine);
                                c.HasPos = true; k += 2;
                            }
                            if (tok.Length != k) return Fail("scroll down 3 또는 scroll down 3 800 450 처럼 써요", i, out err, out errLine);
                            c.Count = dir * Math.Min(n, 100);
                            break;
                        }
                    case "window":
                        {
                            // 프로그램 이름에는 띄어쓰기가 있을 수 있어서 뒤의 숫자 네 개부터 읽음
                            int n = tok.Length;
                            if (n < 6 || !TryCoord(tok[n - 4], out c.RX) || !TryCoord(tok[n - 3], out c.RY) || !TryNum(tok[n - 2], out c.RW) || !TryNum(tok[n - 1], out c.RH) || c.RW == 0 || c.RH == 0)
                                return Fail("window 프로그램 x y 너비 높이 처럼 써요 (녹화하거나 위치를 찍으면 자동으로 들어가요)", i, out err, out errLine);
                            c.Text = string.Join(" ", tok, 1, n - 5);
                            break;
                        }
                    case "break":
                    case "stop":
                        if (tok.Length > 1) return Fail(op + " 뒤에는 아무것도 안 써요", i, out err, out errLine);
                        break;
                    case "loop":
                        {
                            c.Count = 0;
                            if (tok.Length >= 2 && !TryNum(tok[1], out c.Count)) return Fail("반복 횟수는 숫자로 써요 (0 = 무한)", i, out err, out errLine);
                            if (tok.Length > 2) return Fail("loop 뒤에는 횟수 하나만 써요 (예: loop 5 {)", i, out err, out errLine);
                            if (!opens) return Fail("loop 줄 끝에 '{' 를 붙여요 (예: loop 5 {)", i, out err, out errLine);
                            c.Body = new List<Cmd>();
                            cur.Add(c);
                            stack.Push(new Frame { Owner = c, Parent = cur, Line = i });
                            cur = c.Body;
                            continue;
                        }
                    case "if":
                        {
                            int k = 1;
                            if (tok.Length > k && (tok[k].Equals("not", StringComparison.OrdinalIgnoreCase) || tok[k] == "안")) { c.Not = true; k++; }
                            if (tok.Length > k + 1 && IsImageWord(tok[k]))
                            {
                                string bad = BadImgName(tok[k + 1]);
                                if (bad != null) return Fail(bad, i, out err, out errLine);
                                c.Cond = "image"; c.Name = ImgName(tok[k + 1]);
                                string oe = ParseImageOptions(tok, k + 2, c, false, false);
                                if (oe != null) return Fail(oe, i, out err, out errLine);
                            }
                            else if (tok.Length > k && IsColorWord(tok[k]))
                            {
                                c.Cond = "color"; c.Tol = 12;
                                if (tok.Length < k + 4 || !TryCoord(tok[k + 1], out c.A) || !TryCoord(tok[k + 2], out c.B) || !TryHex(tok[k + 3], out c.Rgb))
                                    return Fail("if color x y 색코드 { (예: if color 800 450 FF8800 {)", i, out err, out errLine);
                                if (tok.Length > k + 4 && !TryNum(tok[k + 4], out c.Tol)) return Fail("색 허용 오차는 숫자로 써요", i, out err, out errLine);
                                if (tok.Length > k + 5) return Fail("이해할 수 없는 부분이에요: " + tok[k + 5], i, out err, out errLine);
                            }
                            else if (tok.Length == k + 1 && IsImageWord(tok[k])) return Fail("이미지 이름을 써요 (예: if image 버튼.png {)", i, out err, out errLine);
                            else return Fail("if 뒤에는 image 나 color 가 와요 (예: if image 버튼.png {)", i, out err, out errLine);
                            if (!opens) return Fail("if 줄 끝에 '{' 를 붙여요", i, out err, out errLine);
                            c.Body = new List<Cmd>();
                            cur.Add(c);
                            stack.Push(new Frame { Owner = c, Parent = cur, Line = i });
                            cur = c.Body;
                            continue;
                        }
                }
                cur.Add(c);
            }
            if (stack.Count > 0) return Fail("'{' 를 닫는 '}' 가 없어요", stack.Peek().Line, out err, out errLine);
            return root;
        }

        public static void CollectImages(List<Cmd> cmds, List<Cmd> into)
        {
            foreach (var c in cmds)
            {
                if (c.Name != null) into.Add(c);
                if (c.Body != null) CollectImages(c.Body, into);
                if (c.Else != null) CollectImages(c.Else, into);
            }
        }
    }

}
