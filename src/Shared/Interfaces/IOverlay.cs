namespace POE2FilterAudioImage {
    public interface IOverlay {
        // Each invocation starts an independent alert.
        void Show(Alert alert, string mediaPath);
    }
}
