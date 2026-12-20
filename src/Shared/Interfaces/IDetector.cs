namespace POE2FilterAudioImage {
    public interface IDetector {
        void Register(string sound, float[] mono, int sampleRate);
        void Process(float[] mono, int sampleRate);
        event System.Action<string, double> Match;
    }
}
