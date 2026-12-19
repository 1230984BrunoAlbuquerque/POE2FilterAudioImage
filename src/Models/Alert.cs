namespace POE2FilterAudioImage {
    public class Alert {
        // Older profiles lack this field. Zero is an explicit choice.
        public int? Chance = 100;
        public bool ShouldShow(int roll) { return roll < (Chance ?? 100); }
        public string Sound, Media, Category;
        public int Duration = 3000, FadeIn = 200, FadeOut = 400, Size = 250, Sensitivity = 85, X, Y;
    }
}

