using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace CodexHighlighter
{
    internal sealed class HighlightManagerForm : Form
    {
        internal const int MaxNoteLength = 2000;
        private readonly HighlighterHost host;
        private readonly DataGridView grid;
        private readonly TextBox searchBox;
        private readonly Label countLabel;
        private readonly List<HighlightListItem> allItems = new List<HighlightListItem>();

        internal HighlightManagerForm(HighlighterHost value)
        {
            host = value;
            Text = Ui.T("Codex Highlighter · 高亮数据管理", "Codex Highlighter · Manage highlights");
            Icon = SystemIcons.Information;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1180, 680);
            MinimumSize = new Size(900, 460);
            Font = new Font("Segoe UI", 9F);

            FlowLayoutPanel toolbar = new FlowLayoutPanel();
            toolbar.Dock = DockStyle.Top;
            toolbar.Height = 48;
            toolbar.Padding = new Padding(10, 8, 10, 6);
            toolbar.WrapContents = false;

            Label searchLabel = new Label();
            searchLabel.Text = Ui.T("搜索：", "Search:");
            searchLabel.AutoSize = true;
            searchLabel.Margin = new Padding(0, 7, 2, 0);
            toolbar.Controls.Add(searchLabel);

            searchBox = new TextBox();
            searchBox.Width = 200;
            searchBox.Margin = new Padding(0, 3, 10, 0);
            searchBox.TextChanged += delegate { ApplyFilter(); };
            toolbar.Controls.Add(searchBox);

            toolbar.Controls.Add(CreateButton(Ui.T("刷新", "Refresh"), OnRefresh));
            toolbar.Controls.Add(CreateButton(Ui.T("定位原文", "Show in Codex"), OnReveal));
            toolbar.Controls.Add(CreateButton(Ui.T("编辑笔记", "Edit note"), OnEditNote));
            toolbar.Controls.Add(CreateButton(Ui.T("删除选中", "Delete selected"), OnDeleteSelected));
            toolbar.Controls.Add(CreateButton(Ui.T("清空全部", "Delete all"), OnClearAll));
            toolbar.Controls.Add(CreateButton(Ui.T("导出 Markdown", "Export Markdown"), OnExportMarkdown));
            toolbar.Controls.Add(CreateButton(Ui.T("导出 JSON", "Export JSON"), OnExport));
            toolbar.Controls.Add(CreateButton(Ui.T("导入 JSON", "Import JSON"), OnImport));

            countLabel = new Label();
            countLabel.AutoSize = true;
            countLabel.Margin = new Padding(12, 7, 0, 0);
            toolbar.Controls.Add(countLabel);

            grid = new DataGridView();
            grid.Dock = DockStyle.Fill;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.AutoGenerateColumns = false;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.ColumnHeadersHeight = 36;
            grid.EnableHeadersVisualStyles = false;
            grid.MultiSelect = true;
            grid.ReadOnly = true;
            grid.RowHeadersVisible = false;
            grid.RowTemplate.Height = 34;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.CellFormatting += OnCellFormatting;
            grid.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs eventArgs)
            {
                if (eventArgs.RowIndex >= 0) RevealSelected();
            };

            DataGridViewTextBoxColumn idColumn = new DataGridViewTextBoxColumn();
            idColumn.Name = "Id";
            idColumn.Visible = false;
            grid.Columns.Add(idColumn);

            DataGridViewTextBoxColumn colorColumn = new DataGridViewTextBoxColumn();
            colorColumn.Name = "Color";
            colorColumn.HeaderText = Ui.T("颜色", "Color");
            colorColumn.Width = 75;
            grid.Columns.Add(colorColumn);

            DataGridViewTextBoxColumn quoteColumn = new DataGridViewTextBoxColumn();
            quoteColumn.Name = "Quote";
            quoteColumn.HeaderText = Ui.T("高亮文字", "Highlighted text");
            quoteColumn.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            quoteColumn.MinimumWidth = 260;
            grid.Columns.Add(quoteColumn);

            DataGridViewTextBoxColumn noteColumn = new DataGridViewTextBoxColumn();
            noteColumn.Name = "Note";
            noteColumn.HeaderText = Ui.T("笔记", "Note");
            noteColumn.Width = 220;
            grid.Columns.Add(noteColumn);

            DataGridViewTextBoxColumn contextColumn = new DataGridViewTextBoxColumn();
            contextColumn.Name = "Context";
            contextColumn.HeaderText = Ui.T("页面上下文", "Page context");
            contextColumn.Width = 260;
            grid.Columns.Add(contextColumn);

            DataGridViewTextBoxColumn createdColumn = new DataGridViewTextBoxColumn();
            createdColumn.Name = "Created";
            createdColumn.HeaderText = Ui.T("创建时间", "Created");
            createdColumn.Width = 155;
            grid.Columns.Add(createdColumn);

            Label hint = new Label();
            hint.Dock = DockStyle.Bottom;
            hint.Height = 34;
            hint.Padding = new Padding(12, 8, 0, 0);
            hint.ForeColor = Color.DimGray;
            hint.Text = Ui.T("提示：双击一行可定位到 Codex 当前对话中的原文；修改后 Codex 页面约 2 秒内同步。导入前建议先导出备份。", "Tip: double-click a row to jump to it in the open Codex chat. Changes reach Codex in about 2 seconds. Export a backup before importing.");

            Controls.Add(grid);
            Controls.Add(hint);
            Controls.Add(toolbar);
            Shown += delegate { RefreshData(); };
        }

        private static Button CreateButton(string text, EventHandler handler)
        {
            Button button = new Button();
            button.Text = text;
            button.AutoSize = true;
            button.Height = 30;
            button.Margin = new Padding(3, 1, 3, 0);
            button.Click += handler;
            return button;
        }

        internal void RefreshData()
        {
            allItems.Clear();
            try
            {
                object[] highlights = GetHighlights(host.ReadHighlightData(), false);
                foreach (object raw in highlights)
                {
                    Dictionary<string, object> value = raw as Dictionary<string, object>;
                    if (value == null) continue;
                    HighlightListItem item = new HighlightListItem();
                    item.Id = StringValue(value, "id");
                    item.Color = NormalizeColor(StringValue(value, "color"));
                    item.Quote = CleanText(StringValue(value, "exact"));
                    item.Context = CleanText(StringValue(value, "contextKey"));
                    item.Note = CleanText(StringValue(value, "note"));
                    item.Created = CreatedTime(value);
                    if (item.Id.Length > 0 && item.Quote.Length > 0) allItems.Add(item);
                }
                allItems.Sort(delegate(HighlightListItem left, HighlightListItem right)
                {
                    return right.Created.CompareTo(left.Created);
                });
                ApplyFilter();
            }
            catch (Exception exception)
            {
                MessageBox.Show(this, Ui.T("读取高亮数据失败：", "Could not read highlight data: ") + exception.Message,
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ApplyFilter()
        {
            string query = searchBox.Text.Trim();
            grid.Rows.Clear();
            foreach (HighlightListItem item in allItems)
            {
                if (query.Length > 0 &&
                    item.Quote.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) < 0 &&
                    item.Note.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) < 0 &&
                    item.Context.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }
                grid.Rows.Add(
                    item.Id,
                    ColorLabel(item.Color),
                    item.Quote,
                    item.Note,
                    item.Context,
                    item.Created == DateTime.MinValue
                        ? string.Empty
                        : item.Created.ToString("yyyy-MM-dd HH:mm:ss"));
            }
            countLabel.Text = Ui.T("显示 ", "Showing ") + grid.Rows.Count + Ui.T(" / 共 ", " of ") + allItems.Count + Ui.T(" 条", "");
        }

        private void OnRefresh(object sender, EventArgs eventArgs)
        {
            RefreshData();
        }

        private string SingleSelectedId(string action)
        {
            HashSet<string> ids = SelectedIds();
            if (ids.Count == 1)
            {
                foreach (string id in ids) return id;
            }
            MessageBox.Show(this, Ui.T("请选择一条高亮再", "Select one highlight to ") + action + Ui.T("。", "."), Text,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return null;
        }

        private void OnReveal(object sender, EventArgs eventArgs)
        {
            RevealSelected();
        }

        private void RevealSelected()
        {
            string id = SingleSelectedId(Ui.T("定位", "show it in Codex"));
            if (id == null) return;
            try
            {
                switch (host.RevealHighlight(id))
                {
                    case RevealResult.Revealed:
                        return;
                    case RevealResult.NotConnected:
                        MessageBox.Show(this, Ui.T("高亮器当前没有连接到 Codex。\r\n\r\n", "The highlighter is not connected to Codex.\r\n\r\n") +
                            Ui.T("请退出 Codex，再从“Codex（带高亮）”打开后重试。", "Quit Codex, open \"Codex (with highlights)\", then try again."), Text,
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    case RevealResult.NotInView:
                        MessageBox.Show(this, Ui.T("这条高亮不在 Codex 当前显示的内容里。\r\n\r\n", "This highlight is not in what Codex is showing now.\r\n\r\n") +
                            Ui.T("请先在 Codex 中打开它所在的对话（必要时滚动到附近），再点“定位原文”。", "Open its chat in Codex first (scroll near it if needed), then click \"Show in Codex\"."),
                            Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    default:
                        MessageBox.Show(this, Ui.T("Codex 页面中还没有这条高亮（可能刚修改，尚未同步）。请稍后重试。", "Codex doesn't have this highlight yet (it may have just changed). Try again in a moment."),
                            Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                }
            }
            catch (Exception exception)
            {
                ShowActionError(Ui.T("定位失败", "Show in Codex failed"), exception);
            }
        }

        private void OnEditNote(object sender, EventArgs eventArgs)
        {
            string id = SingleSelectedId(Ui.T("编辑笔记", "edit its note"));
            if (id == null) return;
            try
            {
                string current = host.ReadHighlightData();
                Dictionary<string, object> record = FindHighlight(current, id);
                if (record == null)
                {
                    RefreshData();
                    return;
                }
                string quote = CleanText(StringValue(record, "exact"));
                string note;
                if (!NoteEditorDialog.Edit(this, quote, StringValue(record, "note"), out note)) return;
                host.ReplaceHighlightData(BuildDocumentWithNote(host.ReadHighlightData(), id, note));
                RefreshData();
            }
            catch (Exception exception)
            {
                ShowActionError(Ui.T("保存笔记失败", "Saving the note failed"), exception);
            }
        }

        private void OnExportMarkdown(object sender, EventArgs eventArgs)
        {
            try
            {
                object[] highlights = GetHighlights(host.ReadHighlightData(), false);
                HashSet<string> selected = SelectedIds();
                bool onlySelected = false;
                if (selected.Count > 1)
                {
                    DialogResult choice = MessageBox.Show(this,
                        Ui.T("只导出选中的 ", "Export only the ") + selected.Count + Ui.T(" 条吗？\r\n\r\n选“否”导出全部 ", " selected highlights?\r\n\r\nChoose No to export all ") +
                        highlights.Length + Ui.T(" 条。", "."), Text, MessageBoxButtons.YesNoCancel,
                        MessageBoxIcon.Question);
                    if (choice == DialogResult.Cancel) return;
                    onlySelected = choice == DialogResult.Yes;
                }
                if (onlySelected)
                {
                    List<object> filtered = new List<object>();
                    foreach (object raw in highlights)
                    {
                        Dictionary<string, object> value = raw as Dictionary<string, object>;
                        if (value != null && selected.Contains(StringValue(value, "id"))) filtered.Add(value);
                    }
                    highlights = filtered.ToArray();
                }
                using (SaveFileDialog dialog = new SaveFileDialog())
                {
                    dialog.Title = Ui.T("导出 Codex 高亮为 Markdown", "Export Codex highlights as Markdown");
                    dialog.Filter = Ui.T("Markdown 文件 (*.md)|*.md|所有文件 (*.*)|*.*", "Markdown files (*.md)|*.md|All files (*.*)|*.*");
                    dialog.FileName = "codex-highlights-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".md";
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    File.WriteAllText(dialog.FileName, BuildMarkdown(highlights, DateTime.Now),
                        new UTF8Encoding(false));
                    MessageBox.Show(this, Ui.T("已导出 ", "Exported ") + highlights.Length + Ui.T(" 条到：\r\n", " highlights to:\r\n") + dialog.FileName,
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception exception)
            {
                ShowActionError(Ui.T("导出 Markdown 失败", "Markdown export failed"), exception);
            }
        }

        private void OnDeleteSelected(object sender, EventArgs eventArgs)
        {
            HashSet<string> ids = SelectedIds();
            if (ids.Count == 0)
            {
                MessageBox.Show(this, Ui.T("请先选择要删除的高亮。", "Select the highlights to delete first."), Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DialogResult result = MessageBox.Show(this,
                Ui.T("确定删除选中的 ", "Delete the ") + ids.Count + Ui.T(" 条高亮吗？", " selected highlights?"),
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (result != DialogResult.Yes) return;
            try
            {
                string current = host.ReadHighlightData();
                List<object> kept = new List<object>();
                foreach (object raw in GetHighlights(current, false))
                {
                    Dictionary<string, object> value = raw as Dictionary<string, object>;
                    if (value == null || ids.Contains(StringValue(value, "id"))) continue;
                    kept.Add(value);
                }
                host.ReplaceHighlightData(BuildUpdatedDocument(current, kept.ToArray()));
                RefreshData();
            }
            catch (Exception exception)
            {
                ShowActionError(Ui.T("删除失败", "Delete failed"), exception);
            }
        }

        private void OnClearAll(object sender, EventArgs eventArgs)
        {
            if (allItems.Count == 0) return;
            DialogResult result = MessageBox.Show(this,
                Ui.T("确定删除全部 ", "Delete all ") + allItems.Count + Ui.T(" 条高亮吗？此操作无法撤销。", " highlights? This can't be undone."),
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes) return;
            try
            {
                string current = host.ReadHighlightData();
                host.ReplaceHighlightData(BuildUpdatedDocument(current, new object[0]));
                RefreshData();
            }
            catch (Exception exception)
            {
                ShowActionError(Ui.T("清空失败", "Delete all failed"), exception);
            }
        }

        private void OnExport(object sender, EventArgs eventArgs)
        {
            try
            {
                string current = host.ReadHighlightData();
                if (string.IsNullOrEmpty(current)) current = BuildUpdatedDocument(null, new object[0]);
                using (SaveFileDialog dialog = new SaveFileDialog())
                {
                    dialog.Title = Ui.T("导出 Codex 高亮数据", "Export Codex highlight data");
                    dialog.Filter = Ui.T("JSON 文件 (*.json)|*.json|所有文件 (*.*)|*.*", "JSON files (*.json)|*.json|All files (*.*)|*.*");
                    dialog.FileName = "codex-highlights-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json";
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    File.WriteAllText(dialog.FileName, current, new UTF8Encoding(false));
                    MessageBox.Show(this, Ui.T("已导出到：\r\n", "Exported to:\r\n") + dialog.FileName,
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception exception)
            {
                ShowActionError(Ui.T("导出失败", "Export failed"), exception);
            }
        }

        private void OnImport(object sender, EventArgs eventArgs)
        {
            try
            {
                using (OpenFileDialog dialog = new OpenFileDialog())
                {
                    dialog.Title = Ui.T("导入 Codex 高亮数据", "Import Codex highlight data");
                    dialog.Filter = Ui.T("JSON 文件 (*.json)|*.json|所有文件 (*.*)|*.*", "JSON files (*.json)|*.json|All files (*.*)|*.*");
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    FileInfo file = new FileInfo(dialog.FileName);
                    if (file.Length > 5 * 1024 * 1024)
                    {
                        throw new InvalidDataException(Ui.T("导入文件不能超过 5 MiB。", "The import file can't be larger than 5 MiB."));
                    }
                    string imported = File.ReadAllText(dialog.FileName, Encoding.UTF8);
                    object[] highlights = GetHighlights(imported, true);
                    DialogResult result = MessageBox.Show(this,
                        Ui.T("导入将用文件中的 ", "Importing replaces your current data with the ") + highlights.Length + Ui.T(" 条记录替换当前数据。继续吗？", " highlights in the file. Continue?"),
                        Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2);
                    if (result != DialogResult.Yes) return;
                    host.ReplaceHighlightData(BuildUpdatedDocument(host.ReadHighlightData(), highlights));
                    RefreshData();
                }
            }
            catch (Exception exception)
            {
                ShowActionError(Ui.T("导入失败", "Import failed"), exception);
            }
        }

        private void ShowActionError(string action, Exception exception)
        {
            Log.Write(action, exception);
            MessageBox.Show(this, action + Ui.T("：", ": ") + exception.Message,
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private HashSet<string> SelectedIds()
        {
            HashSet<string> result = new HashSet<string>(StringComparer.Ordinal);
            foreach (DataGridViewRow row in grid.SelectedRows)
            {
                string id = Convert.ToString(row.Cells["Id"].Value);
                if (!string.IsNullOrEmpty(id)) result.Add(id);
            }
            return result;
        }

        private void OnCellFormatting(object sender, DataGridViewCellFormattingEventArgs eventArgs)
        {
            if (grid.Columns[eventArgs.ColumnIndex].Name != "Color") return;
            string label = Convert.ToString(eventArgs.Value);
            Color color = ColorForLabel(label);
            eventArgs.CellStyle.BackColor = color;
            eventArgs.CellStyle.ForeColor = Color.FromArgb(35, 35, 35);
            eventArgs.CellStyle.SelectionBackColor = color;
            eventArgs.CellStyle.SelectionForeColor = Color.FromArgb(20, 20, 20);
        }

        internal static object[] GetHighlights(string json, bool strict)
        {
            if (string.IsNullOrEmpty(json)) return new object[0];
            DataStamp stamp = HighlightDataStore.Stamp(json);
            if (!stamp.Valid) throw new InvalidDataException(Ui.T("高亮 JSON 格式无效。", "Invalid highlight JSON."));
            Dictionary<string, object> root =
                Json.CreateSerializer().DeserializeObject(json) as Dictionary<string, object>;
            object[] source = root["highlights"] as object[];
            if (!strict) return source ?? new object[0];

            List<object> valid = new List<object>();
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (object raw in source ?? new object[0])
            {
                Dictionary<string, object> value = raw as Dictionary<string, object>;
                if (value == null) continue;
                string id = StringValue(value, "id");
                string exact = StringValue(value, "exact");
                if (id.Length == 0 || id.Length > 128 || ids.Contains(id)) continue;
                if (exact.Trim().Length == 0 || exact.Length > 5000) continue;
                ids.Add(id);
                valid.Add(value);
            }
            if (valid.Count != source.Length)
            {
                throw new InvalidDataException(Ui.T("导入文件包含重复或无效的高亮记录。", "The import file has duplicate or invalid highlights."));
            }
            return valid.ToArray();
        }

        internal static Dictionary<string, object> FindHighlight(string json, string id)
        {
            foreach (object raw in GetHighlights(json, false))
            {
                Dictionary<string, object> value = raw as Dictionary<string, object>;
                if (value != null && StringValue(value, "id") == id) return value;
            }
            return null;
        }

        internal static string NormalizeNote(string note)
        {
            string value = (note ?? string.Empty).Replace("\r\n", "\n").Replace("\r", "\n");
            if (value.Length > MaxNoteLength) value = value.Substring(0, MaxNoteLength);
            return value.Trim().Length == 0 ? string.Empty : value;
        }

        internal static string BuildDocumentWithNote(string current, string id, string note)
        {
            object[] highlights = GetHighlights(current, false);
            bool found = false;
            foreach (object raw in highlights)
            {
                Dictionary<string, object> value = raw as Dictionary<string, object>;
                if (value == null || StringValue(value, "id") != id) continue;
                string normalized = NormalizeNote(note);
                if (normalized.Length > 0) value["note"] = normalized;
                else value.Remove("note");
                found = true;
            }
            if (!found) throw new InvalidDataException(Ui.T("这条高亮已不存在，可能刚被删除。", "This highlight no longer exists; it may have just been deleted."));
            return BuildUpdatedDocument(current, highlights);
        }

        internal static string BuildMarkdown(object[] highlights, DateTime exportedAt)
        {
            List<Dictionary<string, object>> records = new List<Dictionary<string, object>>();
            foreach (object raw in highlights ?? new object[0])
            {
                Dictionary<string, object> value = raw as Dictionary<string, object>;
                if (value != null && StringValue(value, "exact").Trim().Length > 0) records.Add(value);
            }
            // Oldest first reads in the order the notes were taken.
            records.Sort(delegate(Dictionary<string, object> left, Dictionary<string, object> right)
            {
                return CreatedTime(left).CompareTo(CreatedTime(right));
            });

            StringBuilder markdown = new StringBuilder();
            markdown.Append(Ui.T("# Codex 高亮导出\n\n", "# Codex highlights\n\n"));
            markdown.Append(Ui.T("导出时间：", "Exported: ")).Append(exportedAt.ToString("yyyy-MM-dd HH:mm"))
                .Append(Ui.T(" · 共 ", " · ")).Append(records.Count).Append(Ui.T(" 条\n", " highlights\n"));
            string currentDay = null;
            foreach (Dictionary<string, object> record in records)
            {
                DateTime created = CreatedTime(record);
                string day = created == DateTime.MinValue ? Ui.T("日期未知", "Unknown date") : created.ToString("yyyy-MM-dd");
                if (day != currentDay)
                {
                    markdown.Append("\n## ").Append(day).Append("\n");
                    currentDay = day;
                }
                markdown.Append('\n');
                foreach (string line in SplitLines(StringValue(record, "exact").Trim()))
                {
                    markdown.Append(line.Length == 0 ? ">" : "> " + line).Append('\n');
                }
                markdown.Append(Ui.T("\n- 颜色：", "\n- Color: ")).Append(ColorLabel(StringValue(record, "color")));
                if (created != DateTime.MinValue) markdown.Append(" · ").Append(created.ToString("HH:mm"));
                markdown.Append('\n');
                string note = NormalizeNote(StringValue(record, "note"));
                if (note.Length > 0)
                {
                    string[] lines = SplitLines(note.Trim());
                    markdown.Append(Ui.T("- 笔记：", "- Note: ")).Append(lines[0]).Append('\n');
                    for (int index = 1; index < lines.Length; index++)
                    {
                        markdown.Append("  ").Append(lines[index]).Append('\n');
                    }
                }
            }
            return markdown.ToString();
        }

        private static string[] SplitLines(string value)
        {
            return (value ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        }

        internal static string BuildUpdatedDocument(string current, object[] highlights)
        {
            DataStamp stamp = HighlightDataStore.Stamp(current);
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["version"] = 1;
            root["revision"] = stamp.Valid ? stamp.Revision + 1 : 1;
            root["updatedAt"] = UnixMilliseconds();
            root["highlights"] = highlights ?? new object[0];
            return Json.CreateSerializer().Serialize(root);
        }

        private static long UnixMilliseconds()
        {
            DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            return (long)(DateTime.UtcNow - epoch).TotalMilliseconds;
        }

        private static string StringValue(Dictionary<string, object> value, string key)
        {
            return value.ContainsKey(key) && value[key] != null
                ? Convert.ToString(value[key])
                : string.Empty;
        }

        private static string CleanText(string value)
        {
            return (value ?? string.Empty)
                .Replace("\r", " ")
                .Replace("\n", " ")
                .Trim();
        }

        private static DateTime CreatedTime(Dictionary<string, object> value)
        {
            try
            {
                if (!value.ContainsKey("createdAt")) return DateTime.MinValue;
                double milliseconds = Convert.ToDouble(value["createdAt"]);
                DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                return epoch.AddMilliseconds(milliseconds).ToLocalTime();
            }
            catch
            {
                return DateTime.MinValue;
            }
        }

        private static string NormalizeColor(string value)
        {
            switch ((value ?? string.Empty).ToLowerInvariant())
            {
                case "green":
                case "cyan":
                case "pink":
                case "purple":
                    return value.ToLowerInvariant();
                default:
                    return "yellow";
            }
        }

        private static string ColorLabel(string value)
        {
            switch (NormalizeColor(value))
            {
                case "green": return Ui.T("绿色", "Green");
                case "cyan": return Ui.T("青色", "Cyan");
                case "pink": return Ui.T("粉色", "Pink");
                case "purple": return Ui.T("紫色", "Purple");
                default: return Ui.T("黄色", "Yellow");
            }
        }

        private static Color ColorForLabel(string label)
        {
            if (label == ColorLabel("green")) return Color.FromArgb(190, 243, 157);
            if (label == ColorLabel("cyan")) return Color.FromArgb(164, 234, 238);
            if (label == ColorLabel("pink")) return Color.FromArgb(244, 177, 230);
            if (label == ColorLabel("purple")) return Color.FromArgb(205, 177, 240);
            return Color.FromArgb(255, 242, 133);
        }

        private sealed class HighlightListItem
        {
            internal string Id;
            internal string Color;
            internal string Quote;
            internal string Context;
            internal string Note;
            internal DateTime Created;
        }
    }

    internal sealed class NoteEditorDialog : Form
    {
        private readonly TextBox noteBox;

        private NoteEditorDialog(string quote, string note)
        {
            Text = Ui.T("编辑高亮笔记", "Edit highlight note");
            Icon = SystemIcons.Information;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(560, 380);
            MinimumSize = new Size(420, 300);
            Font = new Font("Segoe UI", 9F);
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;

            Label quoteLabel = new Label();
            quoteLabel.Dock = DockStyle.Top;
            quoteLabel.Height = 64;
            quoteLabel.Padding = new Padding(12, 10, 12, 4);
            quoteLabel.ForeColor = Color.DimGray;
            quoteLabel.AutoEllipsis = true;
            quoteLabel.Text = Ui.T("高亮文字：", "Highlighted text: ") + quote;

            noteBox = new TextBox();
            noteBox.Dock = DockStyle.Fill;
            noteBox.Multiline = true;
            noteBox.AcceptsReturn = true;
            noteBox.ScrollBars = ScrollBars.Vertical;
            noteBox.MaxLength = HighlightManagerForm.MaxNoteLength;
            noteBox.Text = (note ?? string.Empty).Replace("\r\n", "\n").Replace("\n", "\r\n");

            Panel content = new Panel();
            content.Dock = DockStyle.Fill;
            content.Padding = new Padding(12, 0, 12, 0);
            content.Controls.Add(noteBox);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Bottom;
            buttons.Height = 46;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.Padding = new Padding(10, 8, 10, 6);
            Button cancel = new Button();
            cancel.Text = Ui.T("取消", "Cancel");
            cancel.DialogResult = DialogResult.Cancel;
            cancel.AutoSize = true;
            Button save = new Button();
            save.Text = Ui.T("保存", "Save");
            save.DialogResult = DialogResult.OK;
            save.AutoSize = true;
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(save);
            CancelButton = cancel;

            Controls.Add(content);
            Controls.Add(buttons);
            Controls.Add(quoteLabel);
            Shown += delegate
            {
                noteBox.Focus();
                noteBox.SelectionStart = noteBox.TextLength;
            };
        }

        internal static bool Edit(IWin32Window owner, string quote, string note, out string result)
        {
            using (NoteEditorDialog dialog = new NoteEditorDialog(quote, note))
            {
                bool saved = dialog.ShowDialog(owner) == DialogResult.OK;
                result = saved ? HighlightManagerForm.NormalizeNote(dialog.noteBox.Text) : null;
                return saved;
            }
        }
    }
}
