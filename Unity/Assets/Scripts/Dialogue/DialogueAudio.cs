using System;
using System.IO;
using Hp2.Packages;

namespace Hp2.Dialogue
{
    public sealed class DialogueAudio
    {
        public readonly short[] Samples;
        public readonly int SampleRate, Channels;
        internal byte[] MouthAmplitude { get; private set; }

        private DialogueAudio(short[] samples, int rate, int channels)
        {
            Samples = samples;
            SampleRate = rate;
            Channels = channels;
        }

        public static DialogueAudio Read(UnrealPackage package, PackageExport sound) => Read(package, sound, false);

        internal static DialogueAudio Read(UnrealPackage package, PackageExport sound, bool readMouthAmplitude)
        {
            if (!package.ClassName(sound).Equals("Sound", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Expected Sound export");
            using (var r = new BinaryReader(new MemoryStream(package.ReadPayload(sound), false)))
            {
                if (r.ReadByte() != 0) throw new InvalidDataException("Unexpected dialog property header");
                int format = r.ReadByte();
                r.BaseStream.Position = format == 0 ? 19 : 18;
                int channels = r.ReadInt32(), rate = r.ReadInt32();
                long end = (long)r.ReadInt32() - sound.SerialOffset;
                int bytes = UnrealPackage.Compact(r);
                if (bytes < 0 || end != r.BaseStream.Position + bytes || end > r.BaseStream.Length)
                    throw new InvalidDataException("Invalid sound data range");
                DialogueAudio audio;
                if (format == 0 || format == 2) audio = ReadWave(r, end);
                else
                {
                    if (format != 1 || channels != 1 || rate <= 0)
                        throw new NotSupportedException("Unknown dialog audio encoding");
                    audio = new DialogueAudio(ReadXa(r, bytes), rate, 1);
                }
                if (readMouthAmplitude) audio.MouthAmplitude = ReadMouthAmplitude(r, end, sound.SerialOffset);
                return audio;
            }
        }

        private static byte[] ReadMouthAmplitude(BinaryReader reader, long audioEnd, int serialOffset)
        {
            var stream = reader.BaseStream;
            if (stream.Length - audioEnd < 5) return null;
            stream.Position = audioEnd;
            long lastSample = (long)reader.ReadInt32() - serialOffset;
            int count;
            try { count = UnrealPackage.Compact(reader); }
            catch (Exception error) when (error is EndOfStreamException ||
                error is InvalidDataException || error is OverflowException)
            {
                return null;
            }
            if (count <= 0 || count != lastSample + 1 - stream.Position || lastSample >= stream.Length) return null;
            return reader.ReadBytes(count);
        }

        private static readonly int[] CoefficientA = { 0, 240, 460, 392 };
        private static readonly int[] CoefficientB = { 0, 0, -208, -220 };

        private static short[] ReadXa(BinaryReader r, int bytes)
        {
            var samples = new short[checked(bytes / 15 * 28)];
            int previous = 0, older = 0, index = 0;
            while (index < samples.Length)
            {
                int header = r.ReadByte();
                int predictor = header >> 4, shift = (header & 15) + 8;
                if (predictor >= 4) throw new InvalidDataException("Unknown EA XA predictor");
                for (int i = 0; i < 14; i++)
                {
                    int packed = r.ReadByte();
                    for (int offset = 4; offset >= 0; offset -= 4)
                    {
                        int signed = ((packed >> offset) & 15) << 28;
                        int sample = ((signed >> shift) + CoefficientA[predictor] * previous +
                                      CoefficientB[predictor] * older + 128) >> 8;
                        older = previous;
                        previous = Math.Max(short.MinValue, Math.Min(short.MaxValue, sample));
                        samples[index++] = (short)previous;
                    }
                }
            }
            return samples;
        }

        private static DialogueAudio ReadWave(BinaryReader r, long end)
        {
            if (r.ReadUInt32() != 0x46464952) throw new InvalidDataException("Missing RIFF");
            uint length = r.ReadUInt32();
            long waveEnd = r.BaseStream.Position + length;
            if (waveEnd > end || r.ReadUInt32() != 0x45564157) throw new InvalidDataException("Invalid WAVE");
            int channels = 0, rate = 0;
            while (r.BaseStream.Position + 8 <= waveEnd)
            {
                uint id = r.ReadUInt32(), size = r.ReadUInt32();
                long next = r.BaseStream.Position + size;
                if (next > waveEnd) throw new InvalidDataException("Truncated wave chunk");
                if (id == 0x20746D66 && size >= 16)
                {
                    int encoding = r.ReadUInt16();
                    channels = r.ReadUInt16();
                    rate = r.ReadInt32();
                    r.ReadUInt32();
                    r.ReadUInt16();
                    if (encoding != 1 || r.ReadUInt16() != 16)
                        throw new NotSupportedException("Expected 16-bit PCM dialog");
                }
                if (id == 0x61746164 && channels > 0 && rate > 0)
                {
                    if (size % (channels * 2) != 0) throw new InvalidDataException("Partial PCM frame");
                    var samples = new short[size / 2];
                    for (int i = 0; i < samples.Length; i++) samples[i] = r.ReadInt16();
                    return new DialogueAudio(samples, rate, channels);
                }
                r.BaseStream.Position = next + (size & 1);
            }
            throw new InvalidDataException("Missing PCM data");
        }
    }
}

