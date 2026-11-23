using DonkaPhiPisa.Voice;
using NUnit.Framework;

namespace DonkaPhiPisa.Tests
{
    /// <summary>
    /// The buffer sits between the network and the audio thread. Sample rate 100 keeps the numbers readable:
    /// 0.1 s start delay = 10 samples, 0.5 s max latency = 50 samples.
    /// </summary>
    public class VoiceJitterBufferTests
    {
        private const int Rate = 100;

        private static float[] Ramp(int n, float start = 1f)
        {
            var a = new float[n];
            for (int i = 0; i < n; i++) a[i] = start + i;
            return a;
        }

        [Test]
        public void SilentUntilStartDelayIsBuffered()
        {
            var buffer = new VoiceJitterBuffer(Rate, 0.1f, 0.5f);
            buffer.Write(Ramp(9), 9);
            Assert.AreEqual(0f, buffer.Next(), "should still be buffering with 9 of 10 samples");
        }

        [Test]
        public void PlaysSamplesInOrderOnceBuffered()
        {
            var buffer = new VoiceJitterBuffer(Rate, 0.1f, 0.5f);
            buffer.Write(Ramp(10), 10);
            for (int i = 0; i < 10; i++) Assert.AreEqual(1f + i, buffer.Next());
        }

        [Test]
        public void RebuffersAfterRunningDry()
        {
            var buffer = new VoiceJitterBuffer(Rate, 0.1f, 0.5f);
            buffer.Write(Ramp(10), 10);
            for (int i = 0; i < 10; i++) buffer.Next();

            Assert.AreEqual(0f, buffer.Next(), "empty: silence");
            buffer.Write(Ramp(5, 100f), 5);
            Assert.AreEqual(0f, buffer.Next(), "should wait for the start delay again, not play 5 samples and stutter");
        }

        [Test]
        public void DropsOldestAudioWhenTooFarBehind()
        {
            var buffer = new VoiceJitterBuffer(Rate, 0.1f, 0.5f);
            buffer.Write(Ramp(80), 80); // 30 samples over the 50-sample latency cap

            Assert.AreEqual(31f, buffer.Next(), "the oldest 30 samples should be skipped so voice stays live");
        }

        [Test]
        public void PartialWriteOnlyUsesFirstNSamples()
        {
            var buffer = new VoiceJitterBuffer(Rate, 0.1f, 0.5f);
            buffer.Write(Ramp(20), 10);
            for (int i = 0; i < 10; i++) buffer.Next();
            Assert.AreEqual(0f, buffer.Next(), "samples past n must not be written");
        }
    }
}
