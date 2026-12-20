using System.Collections.Generic;

namespace POE2FilterAudioImage {
    public class Rule {
        public string Category, Sound;
        public string Display { get { return ToString(); } }
        public List<string> Items = new List<string>();
        public override string ToString() { return Category + " — " + Sound; }
    }
}
