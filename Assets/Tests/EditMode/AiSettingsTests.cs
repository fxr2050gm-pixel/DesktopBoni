using DesktopBoni.AI;
using NUnit.Framework;

namespace DesktopBoni.Tests
{
    public sealed class AiSettingsTests
    {
        [TestCase("lmstudio", 1234)]
        [TestCase("ollama", 11434)]
        public void LocalProvidersKeepRemoteKeysAndListsOutOfThePicker(string provider, int port)
        {
            var state = new AiSettingsState();
            state.ApplyConnection(Response("deepseek", "flash", "flash"), AiSettingsRequest.Operation.RefreshModels);
            state.ApplyConnection(Response(provider, "qwen3.5:4b"), AiSettingsRequest.Operation.Provider);
            Assert.That(state.Endpoint, Is.EqualTo("http://127.0.0.1:" + port));
            Assert.That(state.KeyEditable || state.KeyStored, Is.False);
            Assert.That(state.Models, Is.Empty);
            state.ApplyConnection(Response(provider, "", "qwen3.5:4b"), AiSettingsRequest.Operation.RefreshModels);
            Assert.That(state.Model, Is.EqualTo("qwen3.5:4b"));
            state.ApplyConnection(Response("deepseek", "flash"), AiSettingsRequest.Operation.Provider);
            Assert.That(state.Local, Is.False);
            Assert.That(state.KeyStored, Is.True);
            Assert.That(state.Models, Is.Empty);
        }
        private static AiServiceResponse Response(string provider, string selected = "", params string[] ids)
        {
            var models = new AiModel[ids.Length];
            for (int i = 0; i < ids.Length; i++) { models[i] = new AiModel { id = ids[i], name = ids[i] }; }
            return new AiServiceResponse { provider = provider, model = selected, keyStored = true, models = models };
        }

        [Test]
        public void ReopeningSavedProviderCannotDisplayAnotherProvidersModels()
        {
            var state = new AiSettingsState();
            state.ApplyConnection(Response("gemini", "", "gemini-text"), AiSettingsRequest.Operation.RefreshModels);
            Assert.That(state.Models.Length, Is.EqualTo(1));
            state.ApplyConnection(Response("deepseek", "deepseek-choice"), AiSettingsRequest.Operation.Open);
            Assert.That(state.Provider, Is.EqualTo("deepseek"));
            Assert.That(state.Model, Is.EqualTo("deepseek-choice"));
            Assert.That(state.Models, Is.Empty);
        }

        [TestCase(AiSettingsRequest.Operation.Open)]
        [TestCase(AiSettingsRequest.Operation.SaveKey)]
        public void ConfirmedStoredKeyLocksInputUntilExplicitReplacement(AiSettingsRequest.Operation operation)
        {
            var state = new AiSettingsState();
            Assert.That(state.KeyEditable, Is.True);
            state.ApplyConnection(Response("deepseek"), operation);
            Assert.That(state.KeyEditable, Is.False);
            state.BeginKeyReplacement();
            Assert.That(state.KeyEditable, Is.True);
            state.ApplyConnection(Response("deepseek"), AiSettingsRequest.Operation.RefreshModels);
            Assert.That(state.KeyEditable, Is.True);
            state.ApplyConnection(Response("deepseek"), AiSettingsRequest.Operation.SaveKey);
            Assert.That(state.KeyEditable, Is.False);
        }

        [Test]
        public void ProviderChangeAndDeletedKeyResetReplacementMode()
        {
            var state = new AiSettingsState();
            state.ApplyConnection(Response("deepseek"), AiSettingsRequest.Operation.Open);
            state.BeginKeyReplacement();
            state.ApplyConnection(Response("gemini"), AiSettingsRequest.Operation.Provider);
            Assert.That(state.KeyEditable, Is.False);
            var deleted = Response("gemini"); deleted.keyStored = false;
            state.ApplyConnection(deleted, AiSettingsRequest.Operation.DeleteKey);
            Assert.That(state.KeyEditable, Is.True);
        }

        [Test]
        public void RefreshingModelsDoesNotDiscardCurrentUnsavedSelection()
        {
            var state = new AiSettingsState();
            state.ApplyConnection(Response("deepseek", "chosen-model"), AiSettingsRequest.Operation.Open);
            state.ApplyConnection(Response("deepseek", "previously-saved", "chosen-model"), AiSettingsRequest.Operation.RefreshModels);
            Assert.That(state.Model, Is.EqualTo("chosen-model"));
        }

        [TestCase(AiSettingsRequest.Operation.SaveKey)]
        [TestCase(AiSettingsRequest.Operation.DeleteKey)]
        public void ChangingCredentialsInvalidatesModelDiscovery(AiSettingsRequest.Operation operation)
        {
            var state = new AiSettingsState();
            state.ApplyConnection(Response("deepseek", "", "chat"), AiSettingsRequest.Operation.RefreshModels);
            state.ApplyConnection(Response("deepseek"), operation);
            Assert.That(state.Models, Is.Empty);
        }
    }
}
