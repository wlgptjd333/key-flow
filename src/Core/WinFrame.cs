using System;
using System.Collections.Generic;
using System.Drawing;

namespace KeyFlow
{
    // ───────────────────────── 창 기준 좌표 ─────────────────────────
    /// 스크립트의 'window 프로그램 x y 너비 높이' 줄: 아래 좌표들을 찍을 때 그 창이 있던 자리.
    /// 실행할 때 창이 옮겨졌거나 크기가 바뀌었으면 그만큼 좌표를 옮김. 창을 못 찾으면 적힌 좌표 그대로.
    static class WinFrame
    {
        /// from 창에서 찍은 점을 to 창의 같은 자리로 (크기가 다르면 비율대로)
        public static Point Map(Rectangle from, Rectangle to, int x, int y)
        {
            return new Point(Axis(x, from.X, from.Width, to.X, to.Width), Axis(y, from.Y, from.Height, to.Y, to.Height));
        }

        static int Axis(int v, int from, int fromLen, int to, int toLen)
        {
            if (fromLen <= 0 || toLen <= 0) return v;
            if (fromLen == toLen) return v - from + to;
            return to + (int)Math.Round((v - from) * (double)toLen / fromLen);
        }

        /// 이미지 검색 영역처럼 네모난 범위
        public static Rectangle Map(Rectangle from, Rectangle to, Rectangle r)
        {
            Point a = Map(from, to, r.Left, r.Top), b = Map(from, to, r.Right, r.Bottom);
            return Rectangle.FromLTRB(a.X, a.Y, Math.Max(a.X + 1, b.X), Math.Max(a.Y + 1, b.Y));
        }

        public static string Line(string proc, Rectangle r)
        {
            return "window " + proc + " " + r.X + " " + r.Y + " " + r.Width + " " + r.Height;
        }

        public static bool IsFrameLine(string line)
        {
            var w = ScriptParser.StripComment(line).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            return w.Length > 0 && ScriptParser.Canon(w[0]) == "window";
        }

        /// 스크립트에 있는 첫 window 줄 (없거나 잘못 썼으면 null)
        public static Cmd Find(string script)
        {
            foreach (var l in script.Split('\n'))
            {
                if (!IsFrameLine(l)) continue;
                string err; int el;
                var p = ScriptParser.Parse(l, 50, out err, out el);
                return p != null && p.Count == 1 ? p[0] : null;
            }
            return null;
        }

        /// 화면 좌표를 쓰는 명령이 있는지
        public static bool UsesPositions(List<Cmd> cmds)
        {
            foreach (var c in cmds)
            {
                if (c.HasPos || c.HasRegion || c.Op == "move" || c.Op == "waitcolor" || c.Cond == "color") return true;
                if (c.Body != null && UsesPositions(c.Body)) return true;
                if (c.Else != null && UsesPositions(c.Else)) return true;
            }
            return false;
        }
    }
}
