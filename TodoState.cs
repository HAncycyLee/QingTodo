using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace QingTodo
{
    // Missing fields in older lists deserialize to zero, preserving their original order.
    public enum Priority { Normal = 0, Important = 1, Later = 2 }

    public sealed class Todo
    {
        public string Text { get; set; }
        public string Notes { get; set; }
        public bool Done { get; set; }
        public Priority Priority { get; set; }
    }

    public sealed class Board
    {
        public List<Todo> Items { get; set; }
        public List<Priority> Collapsed { get; set; }
        public bool Pinned { get; set; }
        public bool Expanded { get; set; }
        public bool Dark { get; set; }
        public bool? FitContent { get; set; }
        public double? DetailHeight { get; set; }
        public double? Left { get; set; }
        public double? Top { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }

        public Board()
        {
            Items = new List<Todo>();
            Collapsed = new List<Priority>();
            Width = 354;
            Height = 158;
        }

        public static string Normalize(string input)
        {
            return (input ?? "").Replace("\r\n", " ").Replace('\n',' ').Replace('\r',' ').Trim();
        }

        public void SetCollapsed(Priority priority, bool collapsed)
        {
            if (collapsed && !Collapsed.Contains(priority)) Collapsed.Add(priority);
            if (!collapsed) Collapsed.Remove(priority);
        }

        public Todo Add(string text, Priority priority = Priority.Normal)
        {
            text = Normalize(text);
            if (text.Length == 0) return null;
            var item = new Todo { Text = text, Priority = priority };
            Items.Add(item);
            SetCollapsed(priority, false);
            return item;
        }

        // Keep a completed item's position so unchecking it restores the original order.
        public bool MoveBefore(Todo item, Todo next, Priority? destination = null)
        {
            if (item == null || item.Done || item == next || !Items.Contains(item)) return false;
            if (next != null && (next.Done || !Items.Contains(next))) return false;
            Priority group = destination ?? (next == null ? item.Priority : next.Priority);
            if (next != null && next.Priority != group) return false;
            item.Priority = group;
            Items.Remove(item);
            if (next == null) Items.Add(item);
            else Items.Insert(Items.IndexOf(next), item);
            return true;
        }
    }

    public sealed class Store
    {
        public readonly string DirectoryPath;
        public readonly string FileName;
        public bool Recovered { get; private set; }
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };

        public Store(string directory)
        {
            DirectoryPath = directory;
            FileName = Path.Combine(directory, "todos.json");
        }

        private Board Read(string path)
        {
            var data = File.ReadAllText(path, new UTF8Encoding(false, true));
            var fields = json.DeserializeObject(data) as Dictionary<string, object>;
            if (fields == null || !fields.ContainsKey("Items")) throw new InvalidDataException();
            Board board = json.Deserialize<Board>(data);
            if (board.Items == null || board.Items.Any(t => t == null || String.IsNullOrWhiteSpace(t.Text)))
                throw new InvalidDataException();
            if (board.Collapsed == null) board.Collapsed = new List<Priority>();
            foreach (var item in board.Items)
                if (!Enum.IsDefined(typeof(Priority), item.Priority)) item.Priority = Priority.Normal;
            return board;
        }

        public Board Load()
        {
            Directory.CreateDirectory(DirectoryPath);
            string backup = FileName + ".bak";
            if (!File.Exists(FileName) && !File.Exists(backup)) return new Board();
            if (File.Exists(FileName))
            {
                try { return Read(FileName); }
                catch (Exception) { if (!File.Exists(backup)) throw; }
            }
            var previous = Read(backup);
            if (File.Exists(FileName)) File.Move(FileName, FileName + ".damaged-" + DateTime.UtcNow.Ticks);
            Recovered = true;
            Save(previous);
            return previous;
        }

        public void Save(Board board)
        {
            string tmp = FileName + ".tmp";
            string data = json.Serialize(board);
            using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var bytes = new UTF8Encoding(false, true).GetBytes(data);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(FileName)) File.Replace(tmp, FileName, FileName + ".bak");
            else File.Move(tmp, FileName);
        }
    }
}
