using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Unity.InferenceEngine;
using UnityEngine;

namespace Piper
{
    public class PiperManager : MonoBehaviour
    {
        public Unity.InferenceEngine.BackendType backend = Unity.InferenceEngine.BackendType.GPUCompute;
        public Unity.InferenceEngine.ModelAsset model;

        public string voice = "en-us";
        public int sampleRate = 22050;

        private Unity.InferenceEngine.Model _runtimeModel;
        private Unity.InferenceEngine.Worker _worker;

        private void Awake()
        {
            var espeakPath = Path.Combine(Application.streamingAssetsPath, "espeak-ng-data");
            PiperWrapper.InitPiper(espeakPath);

            _runtimeModel = Unity.InferenceEngine.ModelLoader.Load(model);
            _worker = new Unity.InferenceEngine.Worker(_runtimeModel, backend);
        }

        public async Task<AudioClip> TextToSpeech(string text)
        {
            var sw = new System.Diagnostics.Stopwatch();
            sw.Start();

            Debug.Log("Piper Phonemize processing text...");
            var phonemes = PiperWrapper.ProcessText(text, voice);
            Debug.Log($"Piper Phonemize processed text: {sw.ElapsedMilliseconds} ms");

            Debug.Log("Starting Piper inference...");
            sw.Restart();

            var inputLengthsShape = new Unity.InferenceEngine.TensorShape(1);
            var scalesShape = new Unity.InferenceEngine.TensorShape(3);
            using var scalesTensor = new Unity.InferenceEngine.Tensor<float>(scalesShape, new float[] { 0.667f, 1f, 0.8f });

            var audioBuffer = new List<float>();
            for (int i = 0; i < phonemes.Sentences.Length; i++) 
            {
                var sentence = phonemes.Sentences[i];

                var inputPhonemes = sentence.PhonemesIds;
                var inputShape = new Unity.InferenceEngine.TensorShape(1, inputPhonemes.Length);
                using var inputTensor = new Unity.InferenceEngine.Tensor<int>(inputShape, inputPhonemes);
                using var inputLengthsTensor = new Unity.InferenceEngine.Tensor<int>(inputLengthsShape, new int[] { inputPhonemes.Length });

                // Set inputs using the correct API
                _worker.SetInput("input", inputTensor);
                _worker.SetInput("input_lengths", inputLengthsTensor);
                _worker.SetInput("scales", scalesTensor);

                // Schedule the work
                _worker.Schedule();

                // Get output using correct async API
                using var outputTensor = _worker.PeekOutput() as Unity.InferenceEngine.Tensor<float>;
                using var cpuCopyTensor = await outputTensor.ReadbackAndCloneAsync();
                var output = cpuCopyTensor.DownloadToArray();
                
                audioBuffer.AddRange(output);
            }

            Debug.Log($"Finished piper inference: {sw.ElapsedMilliseconds} ms");
            Debug.Log("Saving to audio clip...");
            sw.Restart();

            var audioClip = AudioClip.Create("piper_tts", audioBuffer.Count, 1, sampleRate, false);
            audioClip.SetData(audioBuffer.ToArray(), 0);

            Debug.Log($"Audio clip saved: {sw.ElapsedMilliseconds} ms");

            return audioClip;
        }

        private void OnDestroy()
        {
            PiperWrapper.FreePiper();
            _worker?.Dispose();
        }
    }
}
