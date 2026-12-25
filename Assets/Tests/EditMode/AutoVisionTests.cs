using System;
using System.IO;
using System.Threading.Tasks;
using DesktopBoni.AI;
using NUnit.Framework;

namespace DesktopBoni.Tests
{
    public sealed class AutoVisionTests
    {
        private readonly string identity = new string('a', 64);
        private string root;
        private AutoVisionSettings settings;
        private AutoVisionController controller;
        private int checks, captures, sent, shown;
        private bool primary, ready, remote;
        private ScreenFingerprint frame;
        private string reply;

        [SetUp]
        public void Setup()
        {
            root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            settings = new AutoVisionSettings();
            settings.Load(root);
            checks = captures = sent = shown = 0;
            primary = remote = false;
            ready = true;
            frame = null;
            reply = null;
            controller = new AutoVisionController(settings, Call, (monitor, changed) =>
            {
                captures++; primary = monitor;
                return Task.FromResult(changed(frame ?? Frame(0, captures)) ? "image" : null);
            }, () => ready, line => shown++);
        }

        private Task<AiServiceResponse> Call(string route, AiServiceRequest request)
        {
            Assert.IsTrue(request.spontaneous);
            if (route == "/v1/vision/check")
            {
                checks++;
                return Task.FromResult(new AiServiceResponse { provider = remote ? "deepseek" : "lmstudio",
                    model = remote ? "deepseek-flash" : "qwen", deepSeekVision = true, contextKey = "context" });
            }
            Assert.AreEqual("/v1/vision", route);
            Assert.AreEqual("image", request.screenshot);
            Assert.IsEmpty(request.messages);
            sent++;
            return Task.FromResult(new AiServiceResponse { reply = reply ?? new[] { "Hola", "Buen juego", "Mirá ese color", "Qué lindo día", "Un descanso" }[sent - 1], requestId = request.requestId });
        }

        private static ScreenFingerprint Frame(int percent, long monitor = 1)
        {
            var pixels = new byte[400 * 200 * 4];
            for (int i = 0; i < pixels.Length * percent / 100; i++) { pixels[i] = 200; }
            return new ScreenFingerprint(pixels, 400, 200, monitor);
        }

        [Test]
        public void AccumulatesSmallChangesWithoutSpendingBudget()
        {
            settings.Change(0);
            controller.Tick(0, identity);
            int t = 0;
            foreach (int change in new[] { 0, 0, 2, 5, 6, 10, 11 })
            {
                frame = Frame(change);
                controller.Tick(t += 900, identity);
            }
            Assert.AreEqual(7, captures);
            Assert.AreEqual(2, sent);
            Assert.AreEqual(2, shown);
            StringAssert.Contains("2 de 5", settings.Status);
        }

        [Test]
        public void MonitorChangeAllowsObservationButSuppressesDuplicate()
        {
            settings.Change(0);
            controller.Tick(0, identity);
            frame = Frame(0);
            reply = "¡Qué bonita se ve tu pantalla!";
            controller.Tick(900, identity);
            frame = Frame(0, 2);
            reply = "que bonita se ve tu pantalla...";
            controller.Tick(1800, identity);
            Assert.AreEqual(2, sent);
            Assert.AreEqual(1, shown);
            frame = Frame(20, 2);
            reply = "¡Qué bonita se ve esa pantalla!";
            controller.Tick(2700, identity);
            Assert.AreEqual(3, sent);
            Assert.AreEqual(1, shown);
        }

        [Test]
        public void SilenceAlsoEstablishesBaseline()
        {
            settings.Change(0);
            controller.Tick(0, identity);
            frame = Frame(0);
            reply = "SILENCIO";
            controller.Tick(900, identity);
            controller.Tick(1800, identity);
            Assert.AreEqual(1, sent);
            Assert.AreEqual(0, shown);
        }

        [TearDown]
        public void Cleanup()
        {
            if (Directory.Exists(root)) { Directory.Delete(root, true); }
        }

        [Test]
        public void OffAndBlockedNeverCheckOrCapture()
        {
            controller.Tick(0, identity);
            controller.Tick(5000, identity);
            settings.Change(0);
            ready = false;
            controller.Tick(5001, identity);
            controller.Tick(9000, identity);
            Assert.AreEqual(0, checks + captures);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RespectsIntervalMonitorAndPersistentBudget(bool main)
        {
            settings.Change(0);
            if (main) { settings.Change(1); }
            settings.Change(2);
            controller.Tick(0, identity);
            controller.Tick(1799, identity);
            Assert.AreEqual(0, captures);
            for (int i = 1; i <= 7; i++) { controller.Tick(i * 1800, identity); }
            Assert.AreEqual(main, primary);
            Assert.AreEqual(5, shown);
            Assert.AreEqual(5, sent);
            Assert.AreEqual(5, captures);
            var restored = new AutoVisionSettings();
            restored.Load(root);
            Assert.IsTrue(restored.Enabled);
            Assert.IsFalse(restored.Available);
            restored.Change(0);
            restored.Change(0);
            Assert.IsFalse(restored.Reserve());
        }

        [Test]
        public void ManualPermissionCannotEnableRemote()
        {
            remote = true;
            settings.Change(0);
            controller.Tick(0, identity);
            controller.Tick(900, identity);
            Assert.AreEqual(0, captures);
            settings.Change(4);
            controller.Tick(901, identity);
            controller.Tick(1801, identity);
            Assert.AreEqual(1, shown);
            settings.Change(0);
            settings.Change(0);
            Assert.IsFalse(settings.Remote);
        }
    }
}
