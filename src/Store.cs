using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace QuestHud
{
    public class Board
    {
        public List<Quest> Quests { get; set; }
        public Board() { Quests = new List<Quest>(); }

        internal IEnumerable<Quest> DisplayOrder()
        {
            // OrderBy is stable. Keep newest first in both groups without reordering stored tasks.
            return Quests.AsEnumerable().Reverse().OrderBy(q => q.Steps.All(s => s.Done));
        }
    }

    public class Quest
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public List<Step> Steps { get; set; }
        public string ThreadId { get; set; }
        public Quest() { Steps = new List<Step>(); }
    }

    public class Step
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public bool Done { get; set; }
    }

    public static class Store
    {
        internal static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly Regex ValidId = new Regex(@"\A[a-zA-Z0-9_-]{1,64}\z");

        // The UI and the public list command only see one board at a time.
        // Keep both in a single atomic on-disk transaction.
        private sealed class Snapshot
        {
            public readonly Board Active = new Board();
            public readonly Board Closed = new Board();

            public string Encode()
            {
                if (Closed.Quests.Count == 0) return Json(Active);
                return Json(new {
                    Quests = Active.Quests.ConvertAll(WireQuest),
                    Closed = Closed.Quests.ConvertAll(WireQuest)
                });
            }
        }

        public static string FilePath
        {
            get
            {
                var dir = Environment.GetEnvironmentVariable("QUESTHUD_DATA_DIR");
                if (String.IsNullOrWhiteSpace(dir))
                    dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
                return Path.GetFullPath(Path.Combine(dir, "board.json"));
            }
        }

        public static string NewId() { return Guid.NewGuid().ToString("N"); }

        public static string ValidThreadId(string value)
        {
            Guid id;
            if (value == null || value.Length != 36 || !Guid.TryParseExact(value, "D", out id) || id == Guid.Empty)
                return null;
            return id.ToString("D");
        }

        private static string CheckThreadId(string value)
        {
            var id = ValidThreadId(value);
            if (id == null) throw new InvalidDataException("来源对话 ID 必须是有效的非空 GUID。");
            return id;
        }

        private static string CheckTitle(string title)
        {
            var value = (title ?? "").Trim();
            if (value.Length < 1 || value.Length > 80 || Array.Exists(value.ToCharArray(), Char.IsControl))
                throw new InvalidDataException("标题需为 1 至 80 个字符，请勿换行。");
            Utf8.GetByteCount(value); // Reject unpaired surrogate characters before writing.
            return value;
        }

        private static void CheckId(string id, HashSet<string> seen)
        {
            if (id == null || !ValidId.IsMatch(id))
                throw new InvalidDataException("ID 需为 1 至 64 位英文字母、数字、下划线或短横线。");
            if (!seen.Add(id)) throw new InvalidDataException("重复的 ID：" + id);
        }

        private static void Validate(Snapshot data)
        {
            if (data.Active.Quests == null || data.Active.Quests.Count > 50)
                throw new InvalidDataException("最多可添加 50 个大目标。");
            var quests = new HashSet<string>(StringComparer.Ordinal);
            ValidateQuests(data.Active, quests, false);
            ValidateQuests(data.Closed, quests, true);
        }

        private static void ValidateQuests(Board board, HashSet<string> quests, bool closed)
        {
            foreach (var q in board.Quests)
            {
                if (q == null || q.Steps == null || q.Steps.Count < 1 || q.Steps.Count > 50)
                    throw new InvalidDataException("每个大目标需要 1 至 50 个步骤。");
                CheckId(q.Id, quests);
                q.Title = CheckTitle(q.Title);
                if (q.ThreadId != null) q.ThreadId = CheckThreadId(q.ThreadId);
                var steps = new HashSet<string>(StringComparer.Ordinal);
                foreach (var s in q.Steps)
                {
                    if (s == null) throw new InvalidDataException("步骤不能为空。");
                    if (closed && !s.Done) throw new InvalidDataException("只能关闭已完成的目标。");
                    CheckId(s.Id, steps);
                    s.Title = CheckTitle(s.Title);
                }
            }
        }

        // Check the wire format explicitly: a misspelled field must never be silently
        // discarded when the next writer saves the board.
        private static Dictionary<string, object> Fields(object item, params string[] allowed)
        {
            var raw = item as IDictionary<string, object>;
            if (raw == null) throw new InvalidDataException("需要 JSON 对象。");
            var map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in allowed) map.Add(key, null);
            foreach (var p in raw)
            {
                if (!map.ContainsKey(p.Key) || p.Value == null || map[p.Key] != null)
                    throw new InvalidDataException("JSON 字段无效：" + p.Key);
                map[p.Key] = p.Value;
            }
            return map;
        }

        private static object[] Items(object value)
        {
            var array = value as object[];
            if (array == null) throw new InvalidDataException("需要 Quests、Closed 或 Steps 数组。");
            return array;
        }

        private static Quest ParseQuest(object item, bool requireDone)
        {
            var q = Fields(item, "Id", "Title", "Steps", "ThreadId");
            var quest = new Quest { Id = q["Id"] as string, Title = q["Title"] as string };
            if (q["ThreadId"] != null) quest.ThreadId = CheckThreadId(q["ThreadId"] as string);
            foreach (var child in Items(q["Steps"]))
            {
                var s = Fields(child, "Id", "Title", "Done");
                var done = s["Done"];
                if (!(done is bool) && (requireDone || done != null))
                    throw new InvalidDataException("Done 需为 true 或 false。");
                quest.Steps.Add(new Step {
                    Id = s["Id"] as string, Title = s["Title"] as string, Done = (bool)(done ?? false)
                });
            }
            return quest;
        }

        internal static Quest ParseInput(string json)
        {
            return ParseQuest(new JavaScriptSerializer().DeserializeObject(json), false);
        }

        private static object WireQuest(Quest quest)
        {
            if (quest.ThreadId == null) return new { quest.Id, quest.Title, quest.Steps };
            return quest;
        }

        // The local history can grow beyond the serializer's default two megabytes.
        private static JavaScriptSerializer Serializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
        }

        internal static string Json(object value)
        {
            var board = value as Board;
            if (board != null) value = new { Quests = board.Quests.ConvertAll(WireQuest) };
            else if (value is Quest) value = WireQuest((Quest)value);
            return Serializer().Serialize(value);
        }

        private static Snapshot Load(string path)
        {
            string json;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            using (var input = new StreamReader(file, Utf8))
                json = input.ReadToEnd();
            var root = Fields(Serializer().DeserializeObject(json), "Quests", "Closed");
            var data = new Snapshot();
            foreach (var item in Items(root["Quests"])) data.Active.Quests.Add(ParseQuest(item, true));
            if (root["Closed"] != null)
                foreach (var item in Items(root["Closed"])) data.Closed.Quests.Add(ParseQuest(item, true));
            Validate(data);
            return data;
        }

        public static Board Read() { return Access(null).Active; }
        public static Board ReadClosed() { return Access(null).Closed; }

        public static Board Dismiss(string id)
        {
            return Access(data => {
                var quest = data.Active.Quests.Find(q => q.Id == id);
                if (quest == null) throw new InvalidOperationException("目标不存在或已关闭。");
                if (quest.Steps.Exists(s => !s.Done)) throw new InvalidOperationException("只能关闭已完成的目标。");
                data.Active.Quests.Remove(quest);
                data.Closed.Quests.Add(quest);
            }).Active;
        }

        public static Board Restore(string id)
        {
            return Access(data => {
                var quest = data.Closed.Quests.Find(q => q.Id == id);
                if (quest == null) throw new InvalidOperationException("找不到该已关闭目标。");
                data.Closed.Quests.Remove(quest);
                data.Active.Quests.Add(quest);
            }).Active;
        }

        private static FileStream Lock(string path)
        {
            var timer = Stopwatch.StartNew();
            for (;;)
            {
                try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None); }
                catch (IOException ex)
                {
                    if ((ex.HResult & 0xffff) != 32 || timer.ElapsedMilliseconds > 4000) throw;
                    Thread.Sleep(15);
                }
            }
        }

        public static Board Update(Action<Board> action)
        {
            if (action == null) throw new ArgumentNullException("action");
            return Access(data => {
                // A task replacement from an older client may omit the source.
                // Preserve the original association and never switch conversations.
                var sources = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var q in data.Active.Quests)
                    if (q.ThreadId != null) sources.Add(q.Id, q.ThreadId);
                action(data.Active);
                if (data.Active.Quests == null) return;
                foreach (var q in data.Active.Quests)
                {
                    string source;
                    if (q == null || q.Id == null || !sources.TryGetValue(q.Id, out source)) continue;
                    if (q.ThreadId != null && CheckThreadId(q.ThreadId) != source)
                        throw new InvalidOperationException("此目标已关联其他来源对话。");
                    q.ThreadId = source;
                }
            }).Active;
        }

        private static Snapshot Access(Action<Snapshot> action)
        {
            var path = FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            // Windows may reject an open while ReplaceFile is in progress, even
            // with FileShare.Delete. Serialize local readers with writers too.
            using (Lock(path + ".lock"))
            {
                var existed = File.Exists(path);
                var data = existed ? Load(path) : new Snapshot();
                if (action == null && existed) return data;
                var previous = existed ? data.Encode() : null;
                if (action != null) action(data);
                Validate(data);
                var json = data.Encode();
                if (json == previous) return data;
                var temp = path + "." + NewId() + ".tmp";
                try
                {
                    File.WriteAllText(temp, json, Utf8);
                    if (existed) File.Replace(temp, path, null);
                    else File.Move(temp, path);
                }
                finally
                {
                    if (File.Exists(temp)) File.Delete(temp);
                }
                return data;
            }
        }
    }
}
