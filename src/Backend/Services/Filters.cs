using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace POE2FilterAudioImage {
    public static class Filters {
        public static string Folder {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "My Games", "Path of Exile 2"); }
        }

        internal static bool SafeSound(string sound) {
            if(string.IsNullOrWhiteSpace(sound) || sound.IndexOfAny(Path.GetInvalidPathChars())>=0 || Path.IsPathRooted(sound) || sound.Contains(":")) return false;
            string ext=Path.GetExtension(sound);
            if(!string.Equals(ext,".mp3",StringComparison.OrdinalIgnoreCase) &&
               !string.Equals(ext,".wav",StringComparison.OrdinalIgnoreCase)) return false;
            foreach(string part in sound.Split('/','\\')) {
                if(part.Length==0 || part.EndsWith(".") || part!=part.Trim() ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                    Regex.IsMatch(part,@"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])\s*(\.|$)",RegexOptions.IgnoreCase)) return false;
            }
            return true;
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
                        if(!SafeSound(file)) continue;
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
