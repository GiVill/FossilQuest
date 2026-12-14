using System.IO;
using System.Text;
using UnityEngine;

namespace FossilAR.AI.Utilities
{
    /// <summary>
    /// Converte un AudioClip registrato dal microfono in un array di byte WAV PCM 16-bit mono,
    /// pronto per essere inviato a Groq Whisper.
    /// </summary>
    internal static class WavEncoder
    {
        // Dimensione standard dell'intestazione RIFF/WAVE prima dei campioni PCM.
        const int WaveHeaderSize = 44;

        // Converte i campioni del microfono in un WAV mono a 16 bit.
        // Scarta le registrazioni troppo brevi e quelle quasi mute.
        internal static byte[] Encode(AudioClip clip, int frames)
        {
            if (frames < clip.frequency / 4 || frames > clip.samples)
                return null;

            int channels = clip.channels;
            var samples = new float[frames * channels];
            if (!clip.GetData(samples, 0))
                return null;

            int dataSize = frames * sizeof(short);
            using var stream = new MemoryStream(WaveHeaderSize + dataSize);
            using var writer = new BinaryWriter(stream);
            WriteWaveHeader(writer, clip.frequency, dataSize);

            float energy = 0;
            for (int i = 0; i < samples.Length; i += channels)
            {
                float mono = 0;
                for (int channel = 0; channel < channels; channel++)
                    mono += samples[i + channel];
                mono = Mathf.Clamp(mono / channels, -1, 1);
                energy += mono * mono;
                writer.Write((short)Mathf.RoundToInt(mono * short.MaxValue));
            }
            return energy / frames < .000001f ? null : stream.ToArray();
        }

        // Scrive frequenza, formato PCM mono e dimensione dei dati prima dei campioni audio.
        static void WriteWaveHeader(BinaryWriter writer, int sampleRate, int dataSize)
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(WaveHeaderSize - 8 + dataSize);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(sampleRate);
            writer.Write(sampleRate * sizeof(short));
            writer.Write((short)sizeof(short));
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(dataSize);
        }
    }
}
