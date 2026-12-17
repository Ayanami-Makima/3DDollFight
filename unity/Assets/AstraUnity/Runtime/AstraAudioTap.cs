using UnityEngine;

namespace AstraUnity
{
    // Capture only Unity's listener mix. Never open a microphone or change the audio samples.
    public sealed class AstraAudioTap : MonoBehaviour
    {
        internal volatile System.Action<float[],int> sink;
        void OnAudioFilterRead(float[] samples, int channels) => sink?.Invoke(samples, channels);
    }
}
