using System;
namespace POE2FilterAudioImage {
    public interface IGameAudio {
        event Action<float[], int> MonoSamples;
        void Start(int processId);
        void Stop();
    }
}
