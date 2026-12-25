using System;
using System.Collections;
using System.Threading.Tasks;
using DesktopBoni.AI;
using DesktopBoni.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DesktopBoni.Tests
{
    public sealed class AiConversationTests
    {
        [TestCase("Fufu, ¿podés mirar mi pantalla?", true)]
        [TestCase("Mirá lo que estoy haciendo en pantalla", true)]
        [TestCase("¿Qué ves en mi pantalla?", true)]
        [TestCase("/pantalla leé el título", true)]
        [TestCase("Mirá mi pantalla sin enviar la captura", false)]
        [TestCase("No mires mi pantalla", false)]
        [TestCase("¿Cómo hago para que puedas mirar mi pantalla?", false)]
        [TestCase("Mi pantalla es grande", false)]
        [TestCase("Mirá mi pantalla sin capturar nada", false)]
        public void VisionRequiresExplicitRequest(string message, bool expected)
        { Assert.AreEqual(expected, ScreenRequest.TryParse(message, out _)); }

        [TestCase("Decime qué ves en mi pantalla principal", true)]
        [TestCase("¿Podés decir qué ves en la pantalla?", false)]
        [TestCase("Mirá mi pantalla principal", true)]
        [TestCase("Fufu, ¿podés mirar mi monitor principal?", true)]
        [TestCase("Mirá lo que estoy haciendo en la pantalla principal", true)]
        [TestCase("/pantalla principal ¿Qué ves?", true)]
        [TestCase("¿Qué ves en mi pantalla?", false)]
        [TestCase("Mirá mi pantalla, ¿cuál es el título principal?", false)]
        [TestCase("Mirá mi pantalla principalmente para leer esto", false)]
        public void ScreenTargetIsScopedToThisCommand(string message, bool primary)
        {
            Assert.IsTrue(ScreenRequest.TryParse(message, out bool selected));
            Assert.AreEqual(primary, selected);
            Assert.IsFalse(ScreenRequest.TryParse("No mires mi pantalla principal", out selected));
            Assert.IsFalse(selected);
        }

        [Test]
        public void VisionDefaultsOffAndIsScopedToFlash()
        {
            var view = new AiSettingsState();
            view.ApplyConnection(new AiServiceResponse { provider = "deepseek", model = "deepseek-flash" }, AiSettingsRequest.Operation.Open);
            Assert.IsTrue(view.Flash);
            Assert.IsFalse(view.DeepSeekVision);
            view.ToggleVision();
            Assert.IsTrue(view.DeepSeekVision);
            view.ToggleVision();
            Assert.IsFalse(view.DeepSeekVision);
            view.ApplyConnection(new AiServiceResponse { provider = "deepseek", model = "deepseek-pro" }, AiSettingsRequest.Operation.Open);
            view.ToggleVision();
            Assert.IsFalse(view.DeepSeekVision);
        }

        [TestCase("deepseek", 1, true)]
        [TestCase("deepseek", 0, false)]
        [TestCase("lmstudio", 1, false)]
        [TestCase("gemini", 0, false)]
        [TestCase("ollama", 0, false)]
        public void OnlyAuthorizedVisualTurnGetsOneImage(string provider, int expected, bool permitted)
        {
            var session = new ChatSession(); session.Bind(new string('a', 64));
            int captures = 0, images = 0; bool capturedPrimary = false;
            using (var controller = new AiConversationController((route, request) =>
            {
                if (route == "/v1/vision" && request.screenshot == "jpeg") { images++; }
                if (route == "/v1/chat") { Assert.AreEqual("", request.screenshot); }
                return Task.FromResult(new AiServiceResponse { provider = provider, model = provider == "deepseek" ? "deepseek-flash" : "qwen", deepSeekVision = permitted,
                    contextKey = "same", requestId = request.requestId, reply = "ok" });
            }, session, primary => { capturedPrimary = primary; captures++; return Task.FromResult("jpeg"); }))
            {
                session.Submit("Mirá mi pantalla principal");
                Assert.AreEqual(expected == 1, capturedPrimary);
                session.Submit("Gracias");
                Assert.AreEqual(expected, captures);
                Assert.AreEqual(expected, images);
                Assert.IsFalse(session.CopyHistory().Contains("jpeg"));
                Assert.AreEqual("ok", session.Reply);
            }
        }

        [TestCase("lmstudio", true)]
        [TestCase("ollama", true)]
        [TestCase("gemini", false)]
        public void UnloadPreservesHistoryAndOnlyTargetsLocalModels(string provider, bool local)
        {
            var session = new ChatSession(); session.Bind(new string('a', 64));
            session.ShowReply("Hola");
            int requests = 0;
            using (var controller = new AiConversationController((route, request) =>
            {
                if (route == "/v1/unload") { requests++; }
                return Task.FromResult(new AiServiceResponse { provider = provider, model = "model", message = "Listo" });
            }, session))
            {
                session.OpenHistory();
                Assert.AreEqual(local, session.LocalModel);
                session.RequestUnload();
                Assert.AreEqual(local ? 1 : 0, requests);
                Assert.AreEqual("Hola", session.CopyHistory());
                Assert.AreEqual(local ? "Listo" : "", session.MemoryStatus);
                session.Tick(5, true);
                Assert.AreEqual("", session.MemoryStatus);
            }
        }

        [UnityTest]
        public IEnumerator LateCompletionAfterModelChangeCannotWriteIntoAnotherConversation()
        {
            var session = new ChatSession(); session.Bind(new string('a', 64));
            var pending = new TaskCompletionSource<AiServiceResponse>();
            string id = ""; int cancelled = 0;
            using (var controller = new AiConversationController((route, request) =>
            {
                if (route == "/v1/state") { return Task.FromResult(new AiServiceResponse { contextKey = "configuration" }); }
                if (route == "/v1/chat/cancel") { cancelled++; return Task.FromResult(new AiServiceResponse()); }
                id = request.requestId; return pending.Task;
            }, session))
            {
                session.Submit("hello");
                Assert.That(session.Busy, Is.True);
                session.Bind(new string('b', 64));
                pending.SetResult(new AiServiceResponse { requestId = id, reply = "late" });
                yield return null;
                Assert.That(cancelled, Is.EqualTo(1));
                Assert.That(session.History, Is.Empty);
                Assert.That(session.Reply, Is.Not.EqualTo("late"));
            }
        }

        [UnityTest]
        public IEnumerator CancelWhileStartingDoesNotSendGenerationAfterStateArrives()
        {
            var session = new ChatSession(); session.Bind(new string('a', 64));
            var state = new TaskCompletionSource<AiServiceResponse>(); int generations = 0;
            using (var controller = new AiConversationController((route, request) =>
            {
                if (route == "/v1/state") { return state.Task; }
                if (route == "/v1/chat") { generations++; }
                return Task.FromResult(new AiServiceResponse());
            }, session))
            {
                session.Submit("hello"); session.Cancel();
                state.SetResult(new AiServiceResponse { contextKey = "configuration" });
                yield return null;
                Assert.That(generations, Is.Zero);
                Assert.That(session.Busy, Is.False);
            }
        }

        [Test]
        public void ServiceErrorsRemainRecoverableAndNeverBecomeAssistantContext()
        {
            var session = new ChatSession(); session.Bind(new string('a', 64));
            using (var controller = new AiConversationController((route, request) =>
                route == "/v1/state" ? Task.FromResult(new AiServiceResponse { contextKey = "configuration" })
                : Task.FromException<AiServiceResponse>(new InvalidOperationException("Cuota alcanzada")), session))
            {
                session.Submit("hello");
                Assert.That(session.Busy, Is.False);
                Assert.That(session.Reply, Is.EqualTo("Cuota alcanzada"));
                Assert.That(session.History.Count, Is.EqualTo(2));
            }
        }

        [Test]
        public void WireFormatPreservesUnicodeAndTypedMessageRoles()
        {
            var original = new AiServiceRequest { characterId = new string('a', 64), requestId = new string('b', 32), text = "¿Hola? 🐯",
                messages = new[] { new AiChatMessage("user", "日本語"), new AiChatMessage("assistant", "Sí") } };
            var result = JsonUtility.FromJson<AiServiceRequest>(JsonUtility.ToJson(original));
            Assert.That(result.text, Is.EqualTo(original.text));
            Assert.That(result.messages[0].content, Is.EqualTo("日本語"));
            Assert.That(result.messages[1].role, Is.EqualTo("assistant"));
        }
    }
}
