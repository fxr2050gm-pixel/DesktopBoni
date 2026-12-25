using DesktopBoni.AI;
using DesktopBoni.Core;
using NUnit.Framework;
using System.IO;
using System.Threading;

namespace DesktopBoni.Tests
{
    public sealed class SpeechTests
    {
        [Test]
        public void ReplyLengthIsIndependentAndDefaultsTo500()
        {
            using var speech = new SpeechController(null, null, () => { });
            string daily = speech.Label(9);
            Assert.AreEqual("Por respuesta · 500", speech.Label(16));
            foreach (string label in new[] { "Por respuesta · 1000", "Respuesta completa", "Por respuesta · 240", "Por respuesta · 500" })
            {
                speech.Request(16, "", "");
                speech.Tick();
                Assert.AreEqual(label, speech.Label(16));
                Assert.AreEqual(daily, speech.Label(9));
            }
            string text = new string('x', 999) + "🙂" + new string('y', 1300);
            Assert.AreEqual(500, SpeechController.Excerpt(text).Length);
            Assert.AreEqual(1000, SpeechController.Excerpt(text, 1000).Length);
            string rest = SpeechController.Excerpt(text, -1);
            string rebuilt = "";
            while (rest.Length > 0)
            {
                string part = SpeechController.NextPart(ref rest);
                Assert.That(part.Length, Is.InRange(1, 1000));
                Assert.False(char.IsHighSurrogate(part[part.Length - 1]));
                rebuilt += part;
            }
            Assert.AreEqual(text, rebuilt);
        }

        [Test]
        public void SpeechEnvelopeFollowsVolumeAndClosesInSilence()
        {
            var samples = new float[1024];
            System.Array.Fill(samples, .005f);
            Assert.Zero(SpeechController.MeasureOpening(samples, 0, .04f));
            System.Array.Fill(samples, .04f);
            float quiet = SpeechController.MeasureOpening(samples, 0, .04f);
            System.Array.Fill(samples, -.3f);
            float loud = SpeechController.MeasureOpening(samples, quiet, .04f);
            Assert.That(quiet, Is.GreaterThan(0).And.LessThan(loud));
            Assert.That(loud, Is.LessThanOrEqualTo(.72f));
            System.Array.Clear(samples, 0, samples.Length);
            float closing = SpeechController.MeasureOpening(samples, loud, .04f);
            Assert.That(closing, Is.GreaterThan(0).And.LessThan(loud));
            for (int i = 0; i < 5; i++) { closing = SpeechController.MeasureOpening(samples, closing, .04f); }
            Assert.Zero(closing);
        }

        [Test]
        public void DailyLimitCyclesThroughUnlimitedWithVisibleUsage()
        {
            using var speech = new SpeechController(null, null, () => { });
            foreach (int limit in new[] { 1000, 2000, -1, 200, 500 })
            {
                speech.Request(9, "", "");
                speech.Tick();
                Assert.AreEqual(limit == -1 ? "Sin límite" : $"Límite · {limit} / día", speech.Label(9));
                Assert.AreEqual(limit == -1 ? "Hoy · 0 caracteres" : $"Hoy · 0 / {limit} caracteres", speech.Usage);
            }
        }

        [Test]
        public void OnlyCompletedChatRepliesSpeakOnce()
        {
            var chat = new ChatSession();
            chat.Bind(new string('a', 64));
            int count = 0;
            string id = "";
            chat.Answered += _ => count++;
            chat.Submitted += (key, text) => id = key;
            chat.Greet();
            chat.DismissBubble();
            chat.TryShowAside("Hola");
            chat.Submit("Uno"); chat.Fail(id, "Error");
            chat.Submit("Dos"); chat.Cancel(); chat.Complete(id, "Tarde");
            Assert.AreEqual(0, count);
            chat.Submit("Tres"); chat.Complete(id, "Respuesta"); chat.Complete(id, "Repetida");
            Assert.AreEqual(1, count);
        }

        [Test]
        public void SpeechUsesOnlyTheDialogueWhileHistoryKeepsDetails()
        {
            var chat = new ChatSession();
            string id = "", spoken = "";
            chat.Submitted += (key, text) => id = key;
            chat.Answered += line => spoken += line;
            chat.Submit("Hola");
            chat.Complete(id, "Hola (2026)", false, "Hola");
            Assert.AreEqual("Hola (2026)", chat.Reply);
            Assert.AreEqual("Hola (2026)", chat.History[1].Text);
            chat.Submit("Código");
            chat.Complete(id, "print(42)", false, "");
            Assert.AreEqual("Hola", spoken);
            Assert.AreEqual("print(42)", chat.Reply);
        }

        [Test]
        public void ExcerptCapsTextWithoutSplittingSurrogates()
        {
            Assert.AreEqual("Hola mundo", SpeechController.Excerpt(" Hola\n mundo "));
            Assert.LessOrEqual(SpeechController.Excerpt(new string('x', 310), 240).Length, 240);
            Assert.AreEqual(new string('a', 238) + "…", SpeechController.Excerpt(new string('a', 238) + "🙂abc", 240));
        }

        [Test]
        public void EmptyBufferDoesNotSignalEndOrRepeatSamples()
        {
            var buffer = new SpeechBuffer();
            var output = new float[128];
            buffer.Read(output);
            Assert.IsFalse(buffer.Drained);
            using (var empty = new MemoryStream())
            { Assert.Throws<InvalidDataException>(() => buffer.Receive(empty, CancellationToken.None)); }
            using (var broken = new MemoryStream(new byte[1]))
            { Assert.Throws<InvalidDataException>(() => buffer.Receive(broken, CancellationToken.None)); }
        }
    }
}
