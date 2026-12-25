using System;
using System.IO;

namespace QuestHud
{
    public static class Cli
    {
        private const string Help =
            "quest list\n" +
            "quest closed\n" +
            "quest dismiss <questId>\n" +
            "quest restore <questId>\n" +
            "quest link <questId> <threadId>\n" +
            "quest set <questId> <stepId> done|todo\n" +
            "quest put <quest.json|->\n" +
            "quest add <大目标> <步骤1> [步骤2 ...]\n" +
            "quest append <questId> <步骤标题>";

        private static Quest Find(Board board, string id)
        {
            var q = board.Quests.Find(item => item.Id == id);
            if (q == null) throw new ArgumentException("大目标不存在：" + id);
            return q;
        }

        private static Quest Put(Quest quest)
        {
            Store.Update(board => {
                int index = board.Quests.FindIndex(item => item.Id == quest.Id);
                if (index < 0) board.Quests.Add(quest);
                else board.Quests[index] = quest;
            });
            return quest;
        }

        private static string Run(string[] args)
        {
            if (args.Length == 0 || args[0] == "--help" || args[0] == "help") return Help;
            if (args[0] == "list" && args.Length == 1) return Store.Json(Store.Read());
            if (args[0] == "closed" && args.Length == 1) return Store.Json(Store.ReadClosed());
            if (args[0] == "dismiss" && args.Length == 2) return Store.Json(Store.Dismiss(args[1]));
            if (args[0] == "restore" && args.Length == 2) return Store.Json(Store.Restore(args[1]));
            if (args[0] == "link" && args.Length == 3)
            {
                var board = Store.Update(b => Find(b, args[1]).ThreadId = args[2]);
                return Store.Json(Find(board, args[1]));
            }
            if (args[0] == "put" && args.Length == 2)
            {
                string json;
                if (args[1] == "-")
                {
                    using (var input = new StreamReader(Console.OpenStandardInput(), Store.Utf8))
                        json = input.ReadToEnd();
                }
                else json = File.ReadAllText(args[1], Store.Utf8);
                return Store.Json(Put(Store.ParseInput(json)));
            }
            if (args[0] == "add" && args.Length >= 3)
            {
                var q = new Quest {
                    Id = Store.NewId(), Title = args[1],
                    ThreadId = Store.ValidThreadId(Environment.GetEnvironmentVariable("CODEX_THREAD_ID"))
                };
                for (int i = 2; i < args.Length; i++)
                    q.Steps.Add(new Step { Id = Store.NewId(), Title = args[i] });
                return Store.Json(Put(q));
            }
            if (args[0] == "append" && args.Length == 3)
            {
                var board = Store.Update(b => Find(b, args[1]).Steps.Add(
                    new Step { Id = Store.NewId(), Title = args[2] }));
                return Store.Json(Find(board, args[1]));
            }
            if (args[0] == "set" && args.Length == 4 && (args[3] == "done" || args[3] == "todo"))
            {
                var board = Store.Update(b => {
                    var step = Find(b, args[1]).Steps.Find(s => s.Id == args[2]);
                    if (step == null) throw new ArgumentException("步骤不存在：" + args[2]);
                    step.Done = args[3] == "done";
                });
                return Store.Json(Find(board, args[1]));
            }
            throw new ArgumentException(Help);
        }

        private static void Print(string text, bool error)
        {
            // Pipes are UTF-8 even when started without an attached console.
            if (error ? Console.IsErrorRedirected : Console.IsOutputRedirected)
            {
                var stream = error ? Console.OpenStandardError() : Console.OpenStandardOutput();
                using (var output = new StreamWriter(stream, Store.Utf8)) output.WriteLine(text);
            }
            else (error ? Console.Error : Console.Out).WriteLine(text);
        }

        public static int Main(string[] args)
        {
            try { Print(Run(args), false); return 0; }
            catch (Exception ex) { Print("quest: " + ex.Message, true); return 1; }
        }
    }
}
