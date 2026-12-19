using System;
using System.Collections.Generic;
using KeyFlow;

/// 편집기 동작 테스트 (화면 없이 글자만으로)
static class EditorTests
{
    static Action<bool, string> Check;

    static EditState St(string text, int start, int len) { return new EditState(text, start, len); }

    /// "|" 를 커서 자리로 씀. "[" "]" 는 선택 영역.
    static EditState P(string marked)
    {
        int c = marked.IndexOf('|');
        if (c >= 0) return St(marked.Remove(c, 1), c, 0);
        int a = marked.IndexOf('['); string t = marked.Remove(a, 1);
        int b = t.IndexOf(']'); t = t.Remove(b, 1);
        return St(t, a, b - a);
    }

    static string Show(EditState s)
    {
        if (s == null) return "(null)";
        if (s.Length == 0) return s.Text.Insert(s.Start, "|");
        return s.Text.Insert(s.End, "]").Insert(s.Start, "[");
    }

    static void Eq(EditState got, string want, string name)
    {
        string g = Show(got);
        Check(g == want, name + (g == want ? "" : "  got: " + g.Replace("\n", "⏎") + "  want: " + want.Replace("\n", "⏎")));
    }

    public static void Run(Action<bool, string> check)
    {
        Check = check;

        // ── 주석 켜기/끄기 ──
        Eq(EditOps.ToggleComment(P("press E\nwa|it 100\n")), "press E\n# wa|it 100\n", "comment: current line");
        Eq(EditOps.ToggleComment(P("press E\n# wa|it 100\n")), "press E\nwa|it 100\n", "comment: uncomment current line");
        Eq(EditOps.ToggleComment(P("press E\n#wa|it 100\n")), "press E\nwa|it 100\n", "comment: uncomment '#' without space");
        Eq(EditOps.ToggleComment(P("press E\n// wait| 100")), "press E\nwait| 100", "comment: uncomment '//' too");
        Eq(EditOps.ToggleComment(P("loop 3 {\n    pr|ess E\n}")), "loop 3 {\n    # pr|ess E\n}", "comment: keeps indent");
        Eq(EditOps.ToggleComment(P("[press E\nwait 100]\nclick")), "[# press E\n# wait 100]\nclick", "comment: selected lines, stays selected");
        Eq(EditOps.ToggleComment(P("[# press E\n# wait 100]\nclick")), "[press E\nwait 100]\nclick", "comment: selected lines back on");
        Eq(EditOps.ToggleComment(P("[# press E\nwait 100]")), "[# # press E\n# wait 100]", "comment: mixed selection comments all (keeps old comments)");
        Eq(EditOps.ToggleComment(P("[press E\n\n    wait 100]")), "[# press E\n\n#     wait 100]", "comment: blank lines skipped, mark at smallest indent");
        Eq(EditOps.ToggleComment(P("[press E\n]wait 100")), "[# press E]\nwait 100", "comment: selection ending at next line start leaves that line");
        Eq(EditOps.ToggleComment(P("lo|op 3 {\n    press E\n}\nwait 1")), "# lo|op 3 {\n#     press E\n# }\nwait 1", "comment: on 'loop {' line takes the whole block");
        Eq(EditOps.ToggleComment(P("# lo|op 3 {\n#     press E\n# }\nwait 1")), "lo|op 3 {\n    press E\n}\nwait 1", "comment: and turns the whole block back on");
        Eq(EditOps.ToggleComment(P("i|f image a.png {\n  press E\n} else {\n  press Q\n}\nstop")),
            "# i|f image a.png {\n#   press E\n# } else {\n#   press Q\n# }\nstop", "comment: if/else block as one");
        Eq(EditOps.ToggleComment(P("|loop 3 {\n  press E")), "# |loop 3 {\n  press E", "comment: unclosed block only its line");
        Check(EditOps.ToggleComment(P("|\n\n")) == null, "comment: blank line does nothing");
        {
            string err; int el;
            var done = EditOps.ToggleComment(P("press E\nlo|op 2 {\n  press Q\n}\nwait 5"));
            var prog = ScriptParser.Parse(done.Text, 50, out err, out el);
            Check(prog != null && prog.Count == 2, "comment: commented block still parses and is skipped (" + err + ")");
        }
        Eq(EditOps.ToggleComment(P("type 안녕 #1|")), "# type 안녕 #1|", "comment: type line can be commented");

        // ── 들여쓰기 ──
        Eq(EditOps.IndentOrTab(P("pr|ess")), "pr  |ess", "tab: to next 4-column stop");
        Eq(EditOps.IndentOrTab(P("[press E\nwait 1]")), "[    press E\n    wait 1]", "tab: indents selected lines");
        Eq(EditOps.Outdent(P("[    press E\n  wait 1\nclick]")), "[press E\nwait 1\nclick]", "shift+tab: outdents selected lines");
        Eq(EditOps.Outdent(P("    pre|ss")), "pre|ss", "shift+tab: current line, caret follows");
        Check(EditOps.Outdent(P("pre|ss")) == null, "shift+tab: nothing to outdent");

        // ── 줄 단위 ──
        Eq(EditOps.DuplicateLines(P("a\nb|c\nd")), "a\nbc\nb|c\nd", "duplicate: line, caret on copy");
        Eq(EditOps.DuplicateLines(P("[a\nb]\nc")), "a\nb\n[a\nb]\nc", "duplicate: selected lines");
        Eq(EditOps.DeleteLines(P("a\nb|c\nd")), "a\nd|", "delete line: middle (caret keeps column)");
        Eq(EditOps.DeleteLines(P("a\nb|c")), "a|", "delete line: last line");
        Eq(EditOps.DeleteLines(P("on|ly")), "|", "delete line: only line");
        Eq(EditOps.MoveLines(P("a\nb|\nc"), true), "b|\na\nc", "move up");
        Eq(EditOps.MoveLines(P("a\nb|\nc"), false), "a\nc\nb|", "move down");
        Check(EditOps.MoveLines(P("a|\nb"), true) == null && EditOps.MoveLines(P("a\nb|"), false) == null, "move: stops at the edges");
        Eq(EditOps.MoveLines(P("[a\nb]\nc"), false), "c\n[a\nb]", "move: selected lines together");
        Eq(EditOps.NewLineBelow(P("  pr|ess E\nwait")), "  press E\n  |\nwait", "ctrl+enter: new line below keeps indent");
        Eq(EditOps.NewLineBelow(P("lo|op 3 {\n}")), "loop 3 {\n    |\n}", "ctrl+enter: after '{' indents more");

        // ── Enter ──
        Eq(EditOps.SmartEnter(P("    press E|")), "    press E\n    |", "enter: keeps indent");
        Eq(EditOps.SmartEnter(P("loop 3 {|")), "loop 3 {\n    |\n}", "enter: after '{' adds closing '}'");
        Eq(EditOps.SmartEnter(P("loop 3 {|\n    press E\n}")), "loop 3 {\n    |\n    press E\n}", "enter: no extra '}' when already closed");
        Eq(EditOps.SmartEnter(P("loop 3 {|}")), "loop 3 {\n    |\n}", "enter: between braces");
        Eq(EditOps.SmartEnter(P("if image a.png {  # 메모|")), "if image a.png {  # 메모\n    |\n}", "enter: '{' before a comment still counts");
        Eq(EditOps.SmartEnter(P("type {|")), "type {\n|", "enter: '{' inside type text is just text");
        Eq(EditOps.SmartEnter(P("a\n    |")), "a\n\n    |", "enter: on whitespace-only line moves the indent down");
        Eq(EditOps.TypeCloseBrace(P("loop 3 {\n    press E\n    |")), "loop 3 {\n    press E\n}|", "'}' snaps back to the block's indent");
        Eq(EditOps.TypeCloseBrace(P("loop 1 {\n    loop 2 {\n        press E\n        |")), "loop 1 {\n    loop 2 {\n        press E\n    }|", "'}' nested block");
        Check(EditOps.TypeCloseBrace(P("press E|")) == null, "'}' after text types normally");

        // ── 찾기 · 바꾸기 ──
        Check(EditOps.FindNext("press E\nPRESS q\npress", "press", 1, true) == 8, "find next (ignores case)");
        Check(EditOps.FindNext("press E\npress q", "press", 9, true) == 0, "find next wraps around");
        Check(EditOps.FindNext("press E\npress q\npress", "press", 8, false) == 0, "find previous");
        Check(EditOps.FindNext("press E\npress q\npress", "press", 0, false) == 16, "find previous wraps around");
        Check(EditOps.FindNext("abc", "x", 0, true) == -1, "find: no match");
        Check(EditOps.CountMatches("aXa xa", "xa") == 2 && EditOps.MatchIndex("aXa xa", "xa", 4) == 2, "find: count and index");
        int rc; string rep = EditOps.ReplaceAll("press E\nPress E", "press", "down", out rc);
        Check(rep == "down E\ndown E" && rc == 2, "replace all");

        // ── 바뀐 부분 ──
        int ds, dr; string di;
        EditOps.Diff("press E\nwait 1", "press E\n# wait 1", out ds, out dr, out di);
        Check(ds == 8 && dr == 0 && di == "# ", "diff: insertion");
        EditOps.Diff("aaa", "aa", out ds, out dr, out di);
        Check(dr == 1 && di == "" && ds == 2, "diff: deletion of repeated letter");

        // ── 되돌리기 ──
        {
            var h = new EditHistory("");
            h.Record("p", 1, 0, 1000, false); h.Record("pr", 2, 0, 1100, false); h.Record("pre", 3, 0, 1200, false);
            h.Record("pre\n", 4, 0, 1300, false);
            h.Record("pre\nw", 5, 0, 1400, false);
            var u = h.Undo(); Check(u != null && u.Text == "pre\n", "undo: typed word after Enter undone in one step");
            u = h.Undo(); Check(u != null && u.Text == "pre", "undo: Enter is its own step");
            u = h.Undo(); Check(u != null && u.Text == "", "undo: letters typed together undone together");
            Check(!h.CanUndo, "undo: nothing more");
            var r = h.Redo(); Check(r != null && r.Text == "pre", "redo");
            h.Record("pre!", 4, 0, 9000, false);
            Check(!h.CanRedo, "redo is cleared by a new edit");
        }
        {
            var h = new EditHistory("abc");
            h.Record("abcd", 4, 0, 100, false);
            h.Record("abcde", 5, 0, 100 + EditHistory.MergeMs + 10, false);
            Check(h.Undo().Text == "abcd", "undo: a pause starts a new step");
        }
        {
            var h = new EditHistory("x");
            h.Record("x\npress E", 9, 0, 100, false);
            h.Record("x\npress E\nwait 100", 18, 0, 100, true);
            Check(h.Undo().Text == "x" , "undo: one button that adds two lines is one step");
        }
        {
            var h = new EditHistory("abc");
            h.Record("abcX", 4, 0, 100, false);
            h.UpdateCaret(1, 0);
            h.Record("aYbcX", 2, 0, 200, false);
            var u = h.Undo(); Check(u.Text == "abcX" && u.Start == 1, "undo: jump elsewhere starts a new step and restores the caret");
        }

        // ── 색칠 ──
        {
            var sp = Highlighter.Line("    press E 300  # 메모");
            Check(sp.Count == 3 && sp[0].Kind == Tok.Command && sp[0].Start == 4 && sp[1].Kind == Tok.Number && sp[2].Kind == Tok.Comment && sp[2].Start == 17, "highlight: command, number, comment");
            sp = Highlighter.Line("# press E");
            Check(sp.Count == 1 && sp[0].Kind == Tok.Comment && sp[0].Start == 0 && sp[0].Length == 9, "highlight: whole commented line");
            sp = Highlighter.Line("type 안녕 # 이것도 글자");
            Check(sp.Count == 2 && sp[1].Kind == Tok.Text && sp[1].Start == 5, "highlight: type text stays text");
            sp = Highlighter.Line("if not image 버튼.png in 0 0 800 600 {");
            Check(sp[0].Kind == Tok.Flow && sp[1].Kind == Tok.Flow && sp[2].Kind == Tok.Flow && sp[3].Kind == Tok.File && sp[4].Kind == Tok.Flow && sp[5].Kind == Tok.Number && sp.Count == 9, "highlight: if not image file in region");
            sp = Highlighter.Line("} else {");
            Check(sp.Count == 1 && sp[0].Kind == Tok.Flow, "highlight: } else {");
            sp = Highlighter.Line("if color 800 450 FF8800 {");
            Check(sp.Count == 5 && sp[4].Kind == Tok.Number, "highlight: hex color is a number");
            Check(Highlighter.Line("").Count == 0 && Highlighter.Line("   ").Count == 0, "highlight: blank");
        }

        // ── 단축키 설정 ──
        {
            var custom = new Dictionary<string, string>();
            Check(EditorKeys.Get(custom, "comment") == "Ctrl+/", "keys: default comment is Ctrl+/");
            Check(EditorKeys.Get(null, "nextMacro") == "Ctrl+Tab", "keys: works without saved settings");
            EditorKeys.Set(custom, "comment", "Ctrl+Q");
            Check(EditorKeys.Get(custom, "comment") == "Ctrl+Q" && custom.Count == 1, "keys: custom value saved");
            EditorKeys.Set(custom, "comment", "Ctrl+/");
            Check(custom.Count == 0, "keys: setting back to default stores nothing");
            EditorKeys.Set(custom, "save", "");
            Check(EditorKeys.Get(custom, "save") == "" && EditorKeys.Owner(custom, "Ctrl+S", null) == null, "keys: empty = no shortcut");
            Check(EditorKeys.Owner(custom, "ctrl+d", null).Id == "duplicate", "keys: owner lookup ignores case");
            Check(EditorKeys.Owner(custom, "Ctrl+D", "duplicate") == null, "keys: owner lookup skips itself");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); bool unique = true;
            foreach (var a in EditorKeys.All) { if (!seen.Add(a.Default)) unique = false; if (Hotkey.Parse(a.Default) == null) unique = false; }
            Check(unique, "keys: defaults are unique and parse as hotkeys");
            var hk = Hotkey.Parse("Ctrl+/");
            Check(hk != null && hk.Vk == 0xBF && hk.Ctrl, "keys: Ctrl+/ is the / key (VK_OEM_2)");
        }
        // 예전 저장 파일(EditorKeys 없음)도 읽혀요
        {
            var st = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Store>("{\"Macros\":[],\"HotPlay\":\"F6\"}");
            Check(st.EditorKeys != null && st.EditorKeys.Count == 0, "store: old file without editor keys loads");
            st.EditorKeys["comment"] = "Ctrl+Q";
            var back = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Store>(StoreFile.Serialize(st));
            Check(back.EditorKeys["comment"] == "Ctrl+Q", "store: editor keys round-trip");
        }
    }
}
