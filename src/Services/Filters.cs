using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace POE2FilterAudioImage {
    public class Rule {
        public string Category, Sound;
        public string Display { get { return ToString(); } }
        public List<string> Items = new List<string>();
        public override string ToString() { return Category + " — " + Sound; }
    }

    public static class Filters {
        public static string Folder {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "My Games", "Path of Exile 2"); }
        }

        public static List<Rule> Read(string path) {
            var rules = new List<Rule>();
            var items = new List<string>();
            string category = "";
            bool show = false;
            var lines=File.ReadAllLines(path);
            for (int i=0; i<lines.Length; i++) {
                var raw=lines[i];
                string line = raw.Trim();
                if (Regex.IsMatch(line, @"^(Show|Hide|Minimal)\b")) {
                    show = line.StartsWith("Show");
                    items.Clear();

                } else if (line.StartsWith("#")) {
                    var title=Regex.Match(line, @"^#\s*\[\[\d+\]\]\s*(.+)$");
                    const string separator=@"^\s*#\s*={3,}\s*$";
                    if (title.Success && i>0 && i+1<lines.Length &&
                        Regex.IsMatch(lines[i-1],separator) && Regex.IsMatch(lines[i+1],separator)) {
                        category=title.Groups[1].Value.Trim();
                        show=false;
                    }
                } else if (show && Regex.IsMatch(line, @"^BaseType\s")) {
                    foreach (Match m in Regex.Matches(line.Split('#')[0], "\"([^\"]+)\""))
                        items.Add(m.Groups[1].Value);
                } else if (show) {
                    var match = Regex.Match(line, "^CustomAlertSound(?:Optional)?\\s+\"([^\"]+)\"");
                    if (!match.Success) continue;
                    var sound = match.Groups[1].Value;
                    foreach (var file in sound.Split(';').Select(s=>s.Trim()).Where(s=>s.Length>0 && s!="None")) {
                        string name = category.Length == 0 ? Path.GetFileNameWithoutExtension(file) : category;
                        var rule = rules.Find(r=>r.Sound == file && r.Category == name);
                        if (rule == null) {
                            rule = new Rule { Category=name, Sound=file };
                            rules.Add(rule);
                        }
                        rule.Items.AddRange(items.Except(rule.Items).ToArray());
                    }
                }
            }
            return rules;
        }
    }
}
