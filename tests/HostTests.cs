using System;
using System.Collections.Generic;
using System.IO;

namespace CodexHighlighter
{
    internal static class HostTests
    {
        internal static void Run()
        {
            int summaries = 0;
            for (int failures = 2; failures <= 17280; failures++)
            {
                if (HighlighterHost.ShouldLogFailureSummary(failures)) summaries++;
            }
            // One day of 5-second failures: 10, 100 and one line per hour.
            if (summaries != 26) throw new Exception("Unexpected failure summary count: " + summaries);
            if (HighlighterHost.ShouldLogFailureSummary(1) || HighlighterHost.ShouldLogFailureSummary(11))
                throw new Exception("Failure summaries are too frequent");

            string described = HighlighterHost.DescribeFailure(new InvalidOperationException("outer",
                new IOException("line one\r\nline two")));
            if (described != "IOException: line one  line two")
                throw new Exception("Failure description is not a single root-cause line: " + described);

            string overridden = Environment.GetEnvironmentVariable(AppPaths.HomeOverrideVariable);
            if (string.IsNullOrEmpty(overridden))
                throw new Exception("Tests must run with " + AppPaths.HomeOverrideVariable + " set");
            if (!string.Equals(AppPaths.Root, Path.GetFullPath(overridden), StringComparison.OrdinalIgnoreCase))
                throw new Exception("Data directory override was ignored: " + AppPaths.Root);
            Console.WriteLine("PASS failure log throttling, root-cause summary, isolated data directory");

            // createdAt values fall on different calendar days in every time zone.
            string document = "{\"version\":1,\"revision\":4,\"updatedAt\":5,\"highlights\":[" +
                "{\"id\":\"b\",\"exact\":\"second line A\\nsecond line B\",\"color\":\"green\",\"createdAt\":1764600000000}," +
                "{\"id\":\"a\",\"exact\":\"first quote\",\"color\":\"bogus\",\"createdAt\":1764500000000,\"scopeHash\":\"keep\"}]}";
            string withNote = HighlightManagerForm.BuildDocumentWithNote(document, "a", "  why it matters\r\nline two  ");
            DataStamp stamp = HighlightDataStore.Stamp(withNote);
            if (!stamp.Valid || stamp.Revision != 5 || stamp.Count != 2)
                throw new Exception("Note update produced an invalid document");
            Dictionary<string, object> noted = HighlightManagerForm.FindHighlight(withNote, "a");
            if ((string)noted["note"] != "  why it matters\nline two  " || (string)noted["scopeHash"] != "keep")
                throw new Exception("Note was not stored verbatim or other anchor fields were lost");
            string cleared = HighlightManagerForm.BuildDocumentWithNote(withNote, "a", "   ");
            if (HighlightManagerForm.FindHighlight(cleared, "a").ContainsKey("note"))
                throw new Exception("Blank note was not removed");
            if (HighlightManagerForm.NormalizeNote(new string('x', 2500)).Length != HighlightManagerForm.MaxNoteLength)
                throw new Exception("Note length was not capped");
            bool rejected = false;
            try { HighlightManagerForm.BuildDocumentWithNote(document, "missing", "x"); }
            catch (InvalidDataException) { rejected = true; }
            if (!rejected) throw new Exception("Note for a missing highlight was accepted");

            bool previousChinese = Ui.Chinese;
            Ui.Chinese = false;
            string english = HighlightManagerForm.BuildMarkdown(
                HighlightManagerForm.GetHighlights(withNote, false), new DateTime(2026, 12, 4, 23, 30, 0));
            Ui.Chinese = true;
            string markdown = HighlightManagerForm.BuildMarkdown(
                HighlightManagerForm.GetHighlights(withNote, false), new DateTime(2026, 12, 4, 23, 30, 0));
            Ui.Chinese = previousChinese;
            if (!english.StartsWith("# Codex highlights\n\nExported: 2026-12-04 23:30 · 2 highlights\n", StringComparison.Ordinal) ||
                !english.Contains("- Color: Yellow") || !english.Contains("- Color: Green") ||
                !english.Contains("- Note: why it matters\n  line two\n") ||
                System.Text.RegularExpressions.Regex.IsMatch(english, "[\u4e00-\u9fff]"))
                throw new Exception("Unexpected English Markdown export:\n" + english);
            int first = markdown.IndexOf("> first quote", StringComparison.Ordinal);
            int second = markdown.IndexOf("> second line A\n> second line B", StringComparison.Ordinal);
            if (!markdown.StartsWith("# Codex 高亮导出\n\n导出时间：2026-12-04 23:30 · 共 2 条\n", StringComparison.Ordinal) ||
                first < 0 || second < first ||
                !markdown.Contains("- 颜色：黄色") || !markdown.Contains("- 颜色：绿色") ||
                !markdown.Contains("- 笔记：why it matters\n  line two\n") ||
                markdown.Split(new[] { "\n## " }, StringSplitOptions.None).Length != 3)
                throw new Exception("Unexpected Markdown export:\n" + markdown);
            Console.WriteLine("PASS note editing, field preservation, Markdown export in Chinese and English");

            RunAutoRestartTests();
        }

        private static CodexRootInfo Root(int id, DateTime created, string commandLine)
        {
            CodexRootInfo root = new CodexRootInfo();
            root.ProcessId = id;
            root.CreatedUtc = created;
            root.CommandLine = commandLine;
            return root;
        }

        private static void RunAutoRestartTests()
        {
            const string plain = "\"C:\\Program Files\\WindowsApps\\OpenAI.Codex\\app\\ChatGPT.exe\"";
            const string ported = plain + " --remote-debugging-address=127.0.0.1 --remote-debugging-port=9460";
            DateTime now = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);

            if (CodexAutoRestart.HasDebugPortArgument(plain) || !CodexAutoRestart.HasDebugPortArgument(ported) ||
                CodexAutoRestart.HasDebugPortArgument(null))
                throw new Exception("Debug port argument detection is wrong");
            if (!CodexAutoRestart.IsFresh(now.AddSeconds(-5), now) ||
                CodexAutoRestart.IsFresh(now.AddSeconds(-21), now) ||
                CodexAutoRestart.IsFresh(now.AddSeconds(30), now))
                throw new Exception("Fresh-launch window is wrong");

            // Just opened from the official icon: restart it.
            CodexRootInfo chosen = CodexAutoRestart.ChooseRestartCandidate(
                new List<CodexRootInfo> { Root(10, now.AddSeconds(-3), plain) }, now);
            if (chosen == null || chosen.ProcessId != 10)
                throw new Exception("A fresh launch without the port was not chosen");
            // Already running with highlighting; a second click only hands off.
            if (CodexAutoRestart.ChooseRestartCandidate(new List<CodexRootInfo>
                { Root(10, now.AddMinutes(-30), ported), Root(11, now.AddSeconds(-1), plain) }, now) != null)
                throw new Exception("A hand-off process next to a highlighted instance was chosen");
            // Long-running window opened earlier: never close it.
            if (CodexAutoRestart.ChooseRestartCandidate(new List<CodexRootInfo>
                { Root(10, now.AddMinutes(-30), plain), Root(11, now.AddSeconds(-1), plain) }, now) != null)
                throw new Exception("A window that has been in use was chosen");
            if (CodexAutoRestart.ChooseRestartCandidate(new List<CodexRootInfo>
                { Root(10, now.AddSeconds(-40), plain) }, now) != null)
                throw new Exception("An instance older than the fresh window was chosen");
            if (CodexAutoRestart.ChooseRestartCandidate(new List<CodexRootInfo>(), now) != null)
                throw new Exception("An empty process list produced a candidate");

            if (!CodexAutoRestart.CooldownElapsed(DateTime.MinValue, now) ||
                CodexAutoRestart.CooldownElapsed(now.AddSeconds(-30), now) ||
                !CodexAutoRestart.CooldownElapsed(now.AddMinutes(-3), now))
                throw new Exception("Restart cooldown is wrong");

            if (!CodexAutoRestart.Enabled) throw new Exception("Automatic enable must default to on");
            CodexAutoRestart.Enabled = false;
            bool off = !CodexAutoRestart.Enabled && File.Exists(CodexAutoRestart.DisabledMarker);
            CodexAutoRestart.Enabled = true;
            if (!off || !CodexAutoRestart.Enabled || File.Exists(CodexAutoRestart.DisabledMarker))
                throw new Exception("Automatic enable switch did not persist");
            Console.WriteLine("PASS fresh-launch restart selection, cooldown, opt-out switch");
        }
    }
}
