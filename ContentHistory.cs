using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;


    public record HistoryEntry(string Type, string Topic, string Output, DateTime Timestamp);

    public class ContentHistory
    {
        private readonly List<HistoryEntry> _entries = new();

        public IReadOnlyList<HistoryEntry> Entries => _entries;

        public void Add(string type, string topic, string output) =>
            _entries.Add(new HistoryEntry(type, topic, output, DateTime.Now));

        public void Save(string path) =>
            File.WriteAllText(path, JsonSerializer.Serialize(_entries, new JsonSerializerOptions { WriteIndented = true }));

        public static ContentHistory Load(string path)
        {
            var history = new ContentHistory();
            try
            {
                if (File.Exists(path))
                {
                    var items = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(path));
                    if (items is not null) history._entries.AddRange(items);
                }
            }
            catch (Exception)
            {
                Console.WriteLine("Could not read history.json, starting with empty history.");
            }
            return history;
        }
    }
