"""Offline tests: no real API calls and no user credentials are changed."""
import http.client
import importlib.util
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import threading
import unittest
import urllib.error
import uuid
from unittest.mock import patch

spec = importlib.util.spec_from_file_location("boni_ai_service", Path(__file__).with_name("boni_ai_service.py"))
service = importlib.util.module_from_spec(spec)
spec.loader.exec_module(service)
IDENTITY = "a" * 64
OTHER = "b" * 64
FAKE_KEY = "test-only-no-provider-access"


class FakeVault:
    def __init__(self): self.keys = {}
    def read(self, provider): return self.keys.get(service.credential_id(provider), "")
    def save(self, provider, key): self.keys[service.credential_id(provider)] = key
    def delete(self, provider): self.keys.pop(service.credential_id(provider), None)


class ConfigurationTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.vault = FakeVault()
        self.app = service.Application(self.root, self.vault)
        self.body = {"version": 1, "characterId": IDENTITY, "provider": "deepseek"}

    def test_loading_defaults_does_not_create_files_or_send_network_requests(self):
        with patch.object(service, "remote_json", side_effect=AssertionError("unexpected network")):
            state = self.app.dispatch("/v1/state", self.body)
        self.assertEqual(state["prompt"], service.DEFAULT_PROMPT)
        self.assertFalse(state["keyStored"])
        self.assertEqual(list(self.root.iterdir()), [])

    def test_personality_and_models_survive_restart_and_stay_separate_per_character(self):
        self.app.dispatch("/v1/settings/save", {**self.body, "model": "my-chat", "prompt": "Sos Fufu. 日本語 🐯"})
        self.app.dispatch("/v1/settings/save", {**self.body, "provider": "gemini", "characterId": OTHER,
                                               "model": "gemini-text", "prompt": "Sos Vivian."})
        restored = service.Application(self.root, self.vault)
        self.assertEqual(restored.state(self.body)["prompt"], "Sos Fufu. 日本語 🐯")
        self.assertEqual(restored.state({**self.body, "characterId": OTHER})["prompt"], "Sos Vivian.")
        self.assertEqual(restored.state(self.body)["model"], "my-chat")
        self.assertEqual(restored.state({"characterId": IDENTITY})["provider"], "gemini")

    def test_keys_are_not_returned_or_written_to_configuration(self):
        response = self.app.dispatch("/v1/credentials/save", {**self.body, "apiKey": FAKE_KEY})
        self.assertTrue(response["keyStored"])
        self.assertNotIn(FAKE_KEY, json.dumps(response))
        self.app.dispatch("/v1/settings/save", {**self.body, "model": "", "prompt": "Personalidad."})
        for path in self.root.rglob("*.json"):
            self.assertNotIn(FAKE_KEY, path.read_text(encoding="utf-8"))

    def test_deleting_one_provider_key_preserves_the_other(self):
        self.vault.save("deepseek", "first-key"); self.vault.save("gemini", "second-key")
        self.app.dispatch("/v1/credentials/delete", self.body)
        self.assertEqual(self.vault.read("deepseek"), "")
        self.assertEqual(self.vault.read("gemini"), "second-key")

    def test_corrupt_profile_is_preserved(self):
        path = self.root / "Profiles" / (IDENTITY + ".json")
        path.parent.mkdir(); path.write_text('{"version":99}', encoding="utf-8")
        with self.assertRaises(service.ServiceError):
            self.app.dispatch("/v1/settings/save", {**self.body, "model": "", "prompt": "New"})
        self.assertEqual(path.read_text(), '{"version":99}')

    def test_corrupt_connection_is_preserved(self):
        path = self.root / "settings.json"; path.write_text("not json")
        with self.assertRaises(service.ServiceError):
            self.app.dispatch("/v1/settings/save", {**self.body, "model": "", "prompt": "New"})
        self.assertEqual(path.read_text(), "not json")

    def test_path_traversal_unknown_providers_and_long_prompts_are_rejected(self):
        for changed in ({"characterId": "../../outside"}, {"provider": "custom"}, {"prompt": "a" * 8001}, {"model": "bad\nmodel"}):
            with self.subTest(changed=list(changed)):
                with self.assertRaises(service.ServiceError):
                    self.app.dispatch("/v1/settings/save", {**self.body, "model": "", "prompt": "Valid", **changed})
        self.assertEqual(list(self.root.iterdir()), [])


class ProviderTests(unittest.TestCase):
    def test_deepseek_uses_only_fixed_endpoint_and_bearer_header(self):
        calls = []
        def fetch(url, headers):
            calls.append((url, headers))
            return {"data": [{"id": "chat", "name": "Chat\nmodel"}, {"id": "audio", "output_modalities": ["audio"]}]}
        models = service.list_models("deepseek", FAKE_KEY, fetch)
        self.assertEqual(models, [{"id": "chat", "name": "Chat model"}])
        self.assertEqual(calls, [("https://api.deepseek.com/models", {"Authorization": "Bearer " + FAKE_KEY})])

    def test_gemini_paginates_with_header_key_and_filters_non_chat_models(self):
        calls = []
        def fetch(url, headers):
            calls.append((url, headers))
            if len(calls) == 1:
                return {"models": [{"name": "models/chat", "displayName": "Chat", "supportedGenerationMethods": ["generateContent"]},
                                   {"name": "models/embed", "supportedGenerationMethods": ["embedContent"]},
                                   {"name": "models/tts", "supportedGenerationMethods": ["generateContent"]}], "nextPageToken": "next/&"}
            return {"models": [{"name": "models/chat-pro", "supportedGenerationMethods": ["generateContent"]}]}
        self.assertEqual([m["id"] for m in service.list_models("gemini", FAKE_KEY, fetch)], ["chat", "chat-pro"])
        self.assertNotIn(FAKE_KEY, calls[0][0])
        self.assertEqual(calls[0][1], {"x-goog-api-key": FAKE_KEY})
        self.assertIn("pageToken=next%2F%26", calls[1][0])

    def test_empty_key_never_calls_provider(self):
        with self.assertRaises(service.ServiceError):
            service.list_models("deepseek", "", lambda *_: self.fail("unexpected request"))

    def test_repeating_pagination_is_rejected(self):
        with self.assertRaises(service.ServiceError):
            service.list_models("gemini", FAKE_KEY, lambda *_: {"nextPageToken": "same"})

    def test_http_error_body_and_key_are_not_exposed(self):
        for code in (401, 403, 429, 500):
            with self.subTest(code=code):
                with patch.object(service.urllib.request.OpenerDirector, "open", side_effect=urllib.error.HTTPError(
                        "https://api.deepseek.com/models", code, FAKE_KEY, {}, None)):
                    with self.assertRaises(service.ServiceError) as captured:
                        service.remote_json("https://api.deepseek.com/models", {"Authorization": "Bearer " + FAKE_KEY})
                self.assertNotIn(FAKE_KEY, str(captured.exception))

    def test_credential_bearing_redirects_are_never_followed(self):
        self.assertIsNone(service.NoRedirect().redirect_request(None, None, 302, "", {}, "https://other.invalid"))


class ProtocolTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(); self.addCleanup(self.temp.cleanup)
        self.server = service.Server(service.Application(self.temp.name, FakeVault()), "t" * 48)
        self.thread = threading.Thread(target=self.server.serve_forever, daemon=True); self.thread.start()
        self.addCleanup(self.stop)
    def stop(self):
        self.server.shutdown(); self.server.server_close(); self.thread.join(3)
    def speech_settings(self, **kwargs):
        body = dict(version=1, apiKey=FAKE_KEY, voiceId="testVoice123", model="eleven_v4", dailyLimit=200, enabled=False)
        body.update(kwargs)
        return self.call("/v1/speech/save", body=body)

    def test_reply_limit_defaults_and_persistence(self):
        self.assertEqual(self.speech_settings()[1]["replyLimit"], 500)
        path = Path(self.temp.name) / "speech.json"
        old = json.loads(path.read_text())
        del old["replyLimit"]
        path.write_text(json.dumps(old))
        self.assertEqual(self.call("/v1/speech/state")[1]["replyLimit"], 500)
        for size in (240, 500, 1000, -1):
            self.assertEqual(self.speech_settings(replyLimit=size)[0], 200)
            saved = self.call("/v1/speech/state")[1]
            self.assertEqual((saved["replyLimit"], saved["dailyLimit"]), (size, 200))
        self.assertEqual(self.speech_settings(replyLimit=0)[0], 400)

    def test_whole_reply_checks_budget_before_first_part(self):
        def play(size, rest):
            body = dict(version=1, requestId=uuid.uuid4().hex, text="x"*size, remainingLength=rest)
            return self.call("/v1/speech/play", body=body)
        with patch.object(service.http.client, "HTTPSConnection") as remote:
            remote.return_value.request.side_effect = TimeoutError()
            self.speech_settings(enabled=True, replyLimit=500, dailyLimit=2000)
            self.assertEqual(play(501, 0)[0], 400)
            self.speech_settings(enabled=True, replyLimit=-1, dailyLimit=2000)
            self.assertEqual(play(1000, 1001)[0], 400)
            self.assertEqual(play(1001, 0)[0], 400)
            remote.assert_not_called()
            play(1000, 1000)
            remote.return_value.request.assert_called_once()
            self.assertEqual(self.call("/v1/speech/state")[1]["used"], 1000)

    def test_speech_key_and_opt_in(self):
        code, state = self.speech_settings()
        self.assertEqual(code, 200)
        self.assertTrue(state["keyStored"])
        self.assertNotIn(FAKE_KEY, json.dumps(state))
        self.assertNotIn(FAKE_KEY, (Path(self.temp.name) / "speech.json").read_text())
        with patch.object(service.http.client, "HTTPSConnection") as remote:
            code, _ = self.call("/v1/speech/play", body=dict(version=1, text="Hola", requestId=uuid.uuid4().hex))
            self.assertEqual(code, 400)
            remote.assert_not_called()
        self.assertFalse(self.call("/v1/speech/remove")[1]["keyStored"])

    def test_speech_rejects_invalid_voice_and_model(self):
        self.assertEqual(self.speech_settings(voiceId="../path")[0], 400)
        self.assertEqual(self.speech_settings(model="unknown")[0], 400)
        self.assertEqual(self.speech_settings(dailyLimit=100000)[0], 400)

    def test_speech_stream_preview_and_charge_once(self):
        self.speech_settings()
        body = dict(version=1, requestId=uuid.uuid4().hex, preview=True, text="Ignored", messages=["private"])
        with patch.object(service.http.client, "HTTPSConnection") as remote:
            response = remote.return_value.getresponse.return_value.__enter__.return_value
            response.status = 200
            response.getheader.side_effect = lambda name, fallback: {"character-cost":"98","Content-Type":"audio/pcm"}[name]
            response.read1.side_effect = [b"ab", b"cd", b""]
            conn = http.client.HTTPConnection("127.0.0.1", self.server.server_port, timeout=4)
            conn.request("POST", "/v1/speech/play", json.dumps(body),
                         {"Authorization":"Bearer " + "t"*48, "Content-Type":"application/json"})
            result = conn.getresponse()
            self.assertEqual(result.status, 200)
            self.assertEqual(result.getheader("X-Character-Cost"), "98")
            self.assertEqual(result.read(), b"abcd")
            conn.close()
            sent = json.loads(remote.return_value.request.call_args.kwargs["body"])
            self.assertEqual(sent, {"text":service.VOICE_TEST, "model_id":"eleven_v4"})
            self.assertEqual(self.call("/v1/speech/play", body=body)[0], 400)
            remote.return_value.request.assert_called_once()
        self.assertEqual(self.call("/v1/speech/state")[1]["used"], len(service.VOICE_TEST))

    def test_unlimited_speech_keeps_usage_when_limit_returns(self):
        self.assertEqual(self.speech_settings(dailyLimit=0)[0], 400)
        self.assertEqual(self.speech_settings(enabled=True, dailyLimit=-1)[0], 200)
        with patch.object(service.http.client, "HTTPSConnection") as remote:
            remote.return_value.request.side_effect = TimeoutError()
            def speak():
                body = dict(version=1, requestId=uuid.uuid4().hex, text="a"*220)
                self.call("/v1/speech/play", body=body)
            for _ in range(10):
                speak()
            state = self.call("/v1/speech/state")[1]
            self.assertEqual((state["dailyLimit"], state["used"]), (-1, 2200))
            self.assertEqual(self.speech_settings(enabled=True, dailyLimit=2000)[1]["used"], 2200)
            speak()
            self.assertEqual(remote.return_value.request.call_count, 10)
            self.assertEqual(self.speech_settings(enabled=True, dailyLimit=-1)[1]["used"], 2200)
            speak()
            self.assertEqual(self.call("/v1/speech/state")[1]["used"], 2420)

    def test_speech_limit_survives_model_change(self):
        self.speech_settings(enabled=True)
        with patch.object(service.http.client, "HTTPSConnection") as remote:
            remote.return_value.request.side_effect = TimeoutError()
            body = dict(version=1, requestId=uuid.uuid4().hex, text="a"*175)
            self.assertEqual(self.call("/v1/speech/play", body=body)[0], 400)
            self.assertEqual(self.speech_settings(enabled=True, model="eleven_v3")[1]["used"], 175)
            self.assertEqual(self.call("/v1/speech/play", body=dict(body, requestId=uuid.uuid4().hex))[0], 400)
            remote.return_value.request.assert_called_once()

    def call(self, route="/v1/state", headers=None, body=None):
        connection = http.client.HTTPConnection("127.0.0.1", self.server.server_port, timeout=3)
        defaults = {"Authorization": "Bearer " + "t" * 48, "Content-Type": "application/json"}
        defaults.update(headers or {})
        payload = body if body is not None else {"version": 1, "characterId": IDENTITY}
        connection.request("POST", route, json.dumps(payload), defaults)
        response = connection.getresponse(); data = json.loads(response.read()); code = response.status
        connection.close(); return code, data

    def test_authorized_local_state_request_succeeds(self):
        code, data = self.call(); self.assertEqual(code, 200); self.assertTrue(data["ok"])
    def test_wrong_token_origin_and_wrong_host_are_denied(self):
        for headers in ({"Authorization": "Bearer wrong"}, {"Origin": "http://malicious.invalid"}, {"Host": "malicious.invalid"}):
            self.assertEqual(self.call(headers=headers)[0], 403)
    def test_wrong_version_and_oversized_request_are_denied(self):
        self.assertEqual(self.call(body={"version": 2})[0], 400)
        self.assertEqual(self.call(body={"version": 1, "data": "a" * 70000})[0], 400)
    def test_chat_requires_authentication_and_valid_request(self):
        self.assertEqual(self.call(route="/v1/chat")[0], 400)
        self.assertEqual(self.call(route="/v1/chat", headers={"Authorization": "wrong"})[0], 403)
        self.assertEqual(self.call(route="/v1/chat/cancel", body={"version": 1, "requestId": "f" * 32})[0], 200)

    def test_authenticated_chat_round_trip_uses_saved_configuration(self):
        app = self.server.application
        app.vault.save("deepseek", FAKE_KEY)
        app.store.save("deepseek", "test-chat", IDENTITY, "Persona")
        captured = []
        def generate(*args): captured.append(args); return "Respuesta local de prueba", False
        app.chat.generate = generate
        _, state = self.call()
        identity = uuid.uuid4().hex
        code, result = self.call(route="/v1/chat", body={"version": 1, "characterId": IDENTITY,
                                 "contextKey": state["contextKey"], "requestId": identity, "text": "Hola", "messages": []})
        self.assertEqual(code, 200)
        self.assertEqual(result["requestId"], identity)
        self.assertEqual(result["reply"], "Respuesta local de prueba")
        self.assertEqual(captured[0][0]["prompt"], "Persona")
        self.assertNotIn(FAKE_KEY, json.dumps(result))


class ReplyFilterTests(unittest.TestCase):
    def test_actions_stay_in_chat_only(self):
        self.assertEqual(service.reply_channels("*Se acerca* ¡Hola! (se ríe) 🐯"),
                         ("*Se acerca* ¡Hola! 🐯", "¡Hola!"))

    def test_facts_and_headings(self):
        display, speech = service.reply_channels("- **Qué es:** Un juego (2026).\n- **Qué hay:** Dos fotos.")
        self.assertEqual(display, "- Qué es: Un juego (2026).\n- Qué hay: Dos fotos.")
        self.assertEqual(speech, "Un juego (2026). Dos fotos.")

    def test_silent_content(self):
        for content in ("*se ríe*", "🐯", "https://example.org", "`hola()`", "```py\nprint(42)\n```"):
            self.assertEqual(service.reply_channels(content), (content, ""))

    def test_preserves_emphasis_and_math(self):
        self.assertEqual(service.reply_channels("**se ríe**Hola (piensa: café)"), ("*se ríe*Hola", "Hola"))
        self.assertEqual(service.reply_channels("¡**Hola**! 2 * 3 = 6"), ("¡Hola! 2 * 3 = 6", "¡Hola! 2 * 3 = 6"))

    def test_links_and_stage_directions(self):
        self.assertEqual(service.reply_channels("Mirá [esto](https://example.org) *sonríe*")[1], "Mirá esto")

    def test_qwen_thinking_is_removed_before_filter(self):
        value = {"choices": [{"finish_reason":"stop","message":{"content":"<think>oculto</think>*Saluda* Hola"}}]}
        raw, _ = service.parse_generation("lmstudio", value)
        self.assertEqual(service.reply_channels(raw), ("*Saluda* Hola", "Hola"))


class GenerationTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(); self.addCleanup(self.temp.cleanup)
        self.vault = FakeVault(); self.vault.save("deepseek", FAKE_KEY)
        self.calls = []
        def generate(*args):
            self.calls.append(args)
            return "Hola", False
        self.app = service.Application(self.temp.name, self.vault, generate=generate)
        self.app.store.save("deepseek", "deepseek-flash", IDENTITY, "Personality")
        self.body = {"characterId": IDENTITY, "requestId": uuid.uuid4().hex, "text": "Hello", "messages": [],
                     "contextKey": self.app.state({"characterId": IDENTITY})["contextKey"]}

    def test_generation_uses_saved_identity_and_configuration_without_echoing_secret(self):
        result = self.app.dispatch("/v1/chat", self.body)
        self.assertEqual(result["reply"], "Hola")
        self.assertEqual(self.calls[0][0]["prompt"], "Personality")
        self.assertEqual(self.calls[0][0]["model"], "deepseek-flash")
        self.assertEqual(self.calls[0][1], FAKE_KEY)
        self.assertNotIn(FAKE_KEY, json.dumps(result))
        with self.assertRaises(service.ServiceError): self.app.dispatch("/v1/chat", self.body)
        self.assertEqual(len(self.calls), 1)

    def test_missing_key_model_and_stale_configuration_never_generate(self):
        self.body["contextKey"] = "old"
        with self.assertRaises(service.ServiceError): self.app.dispatch("/v1/chat", self.body)
        self.body["contextKey"] = self.app.state({"characterId": IDENTITY})["contextKey"]
        self.vault.delete("deepseek")
        with self.assertRaises(service.ServiceError): self.app.dispatch("/v1/chat", self.body)
        self.assertFalse(self.calls)

    def test_context_is_validated_as_complete_pairs_without_system_or_tool_roles(self):
        for messages in ([{"role": "system", "content": "inject"}],
                         [{"role": "assistant", "content": "wrong"}, {"role": "user", "content": "order"}],
                         [{"role": "user", "content": "a"}, {"role": "assistant", "content": "x" * 12000}]):
            self.body["messages"] = messages
            with self.assertRaises(service.ServiceError): self.app.dispatch("/v1/chat", self.body)
        self.assertFalse(self.calls)

    def test_cancel_before_start_never_calls_provider(self):
        self.app.dispatch("/v1/chat/cancel", self.body)
        with self.assertRaises(service.ServiceError): self.app.dispatch("/v1/chat", self.body)
        self.assertFalse(self.calls)

    def test_cancel_during_generation_discards_reply_and_blocks_parallel_generation(self):
        entered, release = threading.Event(), threading.Event()
        errors = []
        def generate(*args):
            entered.set(); release.wait(3)
            return "late", False
        self.app.chat.generate = generate
        def worker():
            try: self.app.dispatch("/v1/chat", self.body)
            except service.ServiceError as error: errors.append(str(error))
        thread = threading.Thread(target=worker); thread.start()
        try:
            self.assertTrue(entered.wait(2))
            with self.assertRaises(service.ServiceError):
                self.app.dispatch("/v1/chat", {**self.body, "requestId": uuid.uuid4().hex})
            self.app.dispatch("/v1/chat/cancel", self.body)
            # Configuration remains readable while the remote call is pending.
            self.assertEqual(self.app.dispatch("/v1/state", self.body)["provider"], "deepseek")
        finally:
            release.set(); thread.join(3)
        self.assertEqual(errors, ["Solicitud detenida."])
        self.assertIsNone(self.app.chat.active)

    def test_deepseek_payload_is_text_only_and_disables_reasoning(self):
        state = {"provider": "deepseek", "model": "deepseek-flash", "prompt": "persona"}
        host, path, payload = service.generation_payload(state, "hello", [{"role": "user", "content": "one"}, {"role": "assistant", "content": "two"}])
        self.assertEqual((host, path), ("api.deepseek.com", "/chat/completions"))
        self.assertEqual([m["role"] for m in payload["messages"]], ["system", "user", "assistant", "user"])
        self.assertEqual(payload["thinking"], {"type": "disabled"})
        self.assertLessEqual(payload["max_tokens"], 1024)
        self.assertNotIn("tools", payload)
        self.assertFalse(payload["stream"])

    def test_gemini_payload_uses_system_instruction_and_native_roles(self):
        state = {"provider": "gemini", "model": "gemini-2.5-flash", "prompt": "persona"}
        host, path, payload = service.generation_payload(state, "hello", [{"role": "user", "content": "one"}, {"role": "assistant", "content": "two"}])
        self.assertEqual(host, "generativelanguage.googleapis.com")
        self.assertTrue(path.endswith("gemini-2.5-flash:generateContent"))
        self.assertEqual(payload["systemInstruction"]["parts"][0]["text"], "persona")
        self.assertEqual([m["role"] for m in payload["contents"]], ["user", "model", "user"])
        self.assertEqual(payload["generationConfig"]["thinkingConfig"], {"thinkingBudget": 0})
        self.assertNotIn("tools", payload)
        with self.assertRaises(service.ServiceError):
            service.generation_payload({**state, "model": "../other/path"}, "hello", [])

    def test_parsing_ignores_thoughts_and_rejects_blocked_empty_or_malformed_replies(self):
        self.assertEqual(service.parse_generation("deepseek", {"choices": [{"finish_reason": "stop", "message": {"content": "Hola", "reasoning_content": "private"}}]}), ("Hola", False))
        self.assertEqual(service.parse_generation("gemini", {"candidates": [{"finishReason": "MAX_TOKENS", "content": {"parts": [{"thought": True, "text": "private"}, {"text": "Hola"}]}}]}), ("Hola", True))
        for provider, response in (("deepseek", {}), ("deepseek", {"choices": [{"finish_reason": "stop", "message": {"content": ""}}]}),
                                   ("gemini", {"promptFeedback": {"blockReason": "SAFETY"}}),
                                   ("gemini", {"candidates": [{"finishReason": "SAFETY"}]})):
            with self.assertRaises(service.ServiceError): service.parse_generation(provider, response)

    def test_transport_posts_to_official_host_and_does_not_follow_redirect_or_retry(self):
        state = {"provider": "deepseek", "model": "deepseek-flash", "prompt": "persona"}
        from unittest.mock import MagicMock
        for status in (200, 302, 401, 402, 429, 500):
            connection = MagicMock(); response = connection.getresponse.return_value; response.status = status
            response.read.return_value = json.dumps({"choices": [{"finish_reason": "stop", "message": {"content": "Hola"}}]}).encode()
            with patch.object(service.http.client, "HTTPSConnection", return_value=connection) as factory:
                if status == 200:
                    self.assertEqual(service.generate_text(state, FAKE_KEY, "hello", [], service.Generation("id")), ("Hola", False))
                else:
                    with self.assertRaises(service.ServiceError) as error:
                        service.generate_text(state, FAKE_KEY, "hello", [], service.Generation("id"))
                    self.assertNotIn(FAKE_KEY, str(error.exception))
                self.assertEqual(factory.call_args.args[0], "api.deepseek.com")
                self.assertEqual(connection.request.call_count, 1)
                self.assertEqual(connection.request.call_args.args[0:2], ("POST", "/chat/completions"))
                connection.close.assert_called()


class VisionTests(unittest.TestCase):
    def test_spontaneous_flash_needs_separate_permission_even_after_check(self):
        with tempfile.TemporaryDirectory() as root, patch.object(service.http.client, "HTTPSConnection") as connect:
            vault = FakeVault()
            vault.save("deepseek", FAKE_KEY)
            app = service.Application(root, vault)
            app.dispatch("/v1/settings/save", dict(characterId=IDENTITY, provider="deepseek",
                         model="deepseek-flash", prompt="Persona", deepSeekVision=True))
            body = dict(characterId=IDENTITY, spontaneous=True)
            path = app.store.root / "auto-vision.json"
            app.store.write(path, dict(version=1, enabled=True, remote=False))
            with self.assertRaises(service.ServiceError):
                app.dispatch("/v1/vision/check", body)
            app.store.write(path, dict(version=1, enabled=True, remote=True))
            state = app.dispatch("/v1/vision/check", body)
            app.store.write(path, dict(version=1, enabled=False, remote=True))
            with self.assertRaises(service.ServiceError):
                app.dispatch("/v1/vision", dict(body, requestId=uuid.uuid4().hex, contextKey=state["contextKey"],
                             text="Comentario", messages=[], screenshot="/9j/2Q=="))
            connect.assert_not_called()

    def test_visual_commands_do_not_replace_the_question_or_change_text_chat(self):
        state = dict(provider="lmstudio", model="qwen", prompt="Persona")
        _, _, plain = service.generation_payload(state, "Hola", [])
        self.assertEqual(plain["messages"], [{"role":"system", "content":"Persona"},
                                             {"role":"user", "content":"Hola"}])
        for command, expected in (("/pantalla", "¿Qué ves en mi pantalla?"),
                                  ("/pantalla principal", "¿Qué ves en mi pantalla?"),
                                  ("/PANTALLA principal ¿Qué error hay?", "¿Qué error hay?"),
                                  ("/pantalla Leé el título", "Leé el título")):
            _, _, payload = service.generation_payload(dict(state, screenshot="/9j/2Q=="), command, [])
            message = payload["messages"][-1]["content"][0]["text"]
            self.assertEqual(message.splitlines()[0], expected)
            self.assertIn("Persona", payload["messages"][0]["content"])

    def test_flash_requires_persisted_permission_and_rechecks_after_capture(self):
        with tempfile.TemporaryDirectory() as root, patch.object(service.http.client, "HTTPSConnection") as connect:
            vault = FakeVault()
            app = service.Application(root, vault)
            choice = dict(characterId=IDENTITY, provider="deepseek", model="deepseek-flash", prompt="Persona")
            app.dispatch("/v1/settings/save", choice)
            with self.assertRaises(service.ServiceError):
                app.dispatch("/v1/vision/check", dict(choice, deepSeekVision=True))
            app.dispatch("/v1/settings/save", dict(choice, deepSeekVision=True))
            with self.assertRaises(service.ServiceError):
                app.dispatch("/v1/vision/check", choice)
            vault.save("deepseek", FAKE_KEY)
            app = service.Application(root, vault)
            state = app.dispatch("/v1/vision/check", choice)
            self.assertTrue(state["deepSeekVision"])
            body = dict(characterId=IDENTITY, requestId=uuid.uuid4().hex, contextKey=state["contextKey"],
                        text="Mirá mi pantalla principal", messages=[], screenshot="/9j/2Q==")
            app.dispatch("/v1/settings/save", dict(choice, deepSeekVision=False))
            with self.assertRaises(service.ServiceError):
                app.dispatch("/v1/vision", dict(body, deepSeekVision=True))
            connect.assert_not_called()
            app.dispatch("/v1/settings/save", dict(choice, deepSeekVision=True))
            response = connect.return_value.getresponse.return_value
            response.status = 200
            response.read.return_value = b'{"choices":[{"finish_reason":"stop","message":{"content":"Bien"}}]}'
            self.assertEqual("Bien", app.dispatch("/v1/vision", body)["reply"])
            self.assertEqual(connect.call_args.args[0], "api.deepseek.com")
            method, path, data, headers = connect.return_value.request.call_args.args
            self.assertEqual((method,path), ("POST","/chat/completions"))
            self.assertEqual(headers["Authorization"], "Bearer " + FAKE_KEY)
            self.assertEqual(json.loads(data)["messages"][-1]["content"][1]["image_url"]["url"],
                             "data:image/jpeg;base64,/9j/2Q==")
            self.assertEqual(data.count(b"image/jpeg"), 1)
            self.assertEqual(connect.return_value.request.call_count, 1)

    def test_flash_permission_cannot_enable_other_models_or_string_values(self):
        with tempfile.TemporaryDirectory() as root:
            vault = FakeVault()
            vault.save("deepseek", FAKE_KEY)
            app = service.Application(root, vault)
            for model, flag in (("deepseek-pro", True), ("deepseek-flash", "false"), ("deepseek-flash", 1)):
                app.store.save("deepseek", model, IDENTITY, "Persona", flag)
                with self.assertRaises(service.ServiceError):
                    app.dispatch("/v1/vision/check", {"characterId": IDENTITY})

    def test_vision_only_attaches_to_current_local_turn(self):
        entry = {"type": "llm", "key": "qwen", "capabilities": {"vision": True}}
        with tempfile.TemporaryDirectory() as root, patch.object(service, "local_json") as local:
            app = service.Application(root, object())
            app.store.save("lmstudio", "qwen", IDENTITY, "Persona")
            local.return_value = {"models": [entry]}
            state = app.dispatch("/v1/vision/check", {"characterId": IDENTITY})
            context = [{"role":"user","content":"hola"}, {"role":"assistant","content":"bien"}]
            body = dict(characterId=IDENTITY, requestId=uuid.uuid4().hex, contextKey=state["contextKey"],
                        text="Mirá mi pantalla", messages=context, screenshot="/9j/2Q==")
            local.side_effect = [{"models":[entry]}, {"choices":[{"finish_reason":"stop","message":{"content":"Listo"}}]}]
            result = app.dispatch("/v1/vision", body)
            messages = local.call_args.args[1]["messages"]
            self.assertEqual(messages[1:-1], context)
            self.assertEqual(messages[-1]["content"][1]["image_url"]["url"], "data:image/jpeg;base64,/9j/2Q==")
            self.assertNotIn("screenshot", result)
            self.assertNotIn("screenshot", app.state(body))
            with self.assertRaises(service.ServiceError):
                app.dispatch("/v1/chat", body)

    def test_preflight_requires_vision_and_rejects_remote(self):
        with tempfile.TemporaryDirectory() as root, patch.object(service, "local_json") as local:
            app = service.Application(root, FakeVault())
            body = {"characterId":IDENTITY}
            for provider in ("deepseek","gemini","ollama"):
                app.store.save(provider, "model", IDENTITY, "Persona")
                with self.assertRaises(service.ServiceError):
                    app.dispatch("/v1/vision/check", body)
                with self.assertRaises(service.ServiceError):
                    app.dispatch("/v1/vision", dict(body, requestId=uuid.uuid4().hex, text="test",
                        screenshot="/9j/2Q==", contextKey=app.state(body)["contextKey"]))
            local.assert_not_called()
            app.store.save("lmstudio", "model", IDENTITY, "Persona")
            local.return_value = {"models":[{"key":"model","type":"llm"}]}
            with self.assertRaises(service.ServiceError):
                app.dispatch("/v1/vision/check", body)
            for image in ("", "!!!!", "YWJj"):
                with self.assertRaises(service.ServiceError):
                    app.dispatch("/v1/vision", dict(body, requestId=uuid.uuid4().hex, text="test",
                        screenshot=image, contextKey=app.state(body)["contextKey"]))


class LocalProviderTests(unittest.TestCase):
    def test_shutdown_tracks_inference_once_across_provider_changes(self):
        engine = service.ChatEngine(service.generate_text)
        with patch.object(service, "unload_model") as unload, patch.object(service, "local_json") as local:
            engine.release_local_models()
            unload.assert_not_called()
            engine = service.ChatEngine(service.generate_text)
            for provider in ("lmstudio", "lmstudio", "ollama"):
                local.side_effect = [{"models": [{"type": "llm", "key": "qwen", "name": "qwen"}]},
                                     {"choices": [{"message": {"content": "Hola"}, "finish_reason": "stop"}],
                                      "done": True, "message": {"content": "Hola"}}]
                engine.run(uuid.uuid4().hex, dict(provider=provider, model="qwen", prompt="test"), "", "hi", [])
            engine.release_local_models()
            engine.release_local_models()
            self.assertEqual(unload.call_count, 2)
            unload.assert_any_call("lmstudio", "qwen")
            unload.assert_any_call("ollama", "qwen")

    def test_shutdown_cancels_generation_and_tolerates_offline_server(self):
        engine = service.ChatEngine(service.generate_text)
        active = engine.active = service.Generation("pending")
        active.local_target = ("lmstudio", "qwen")
        with patch.object(service, "unload_model", side_effect=service.ServiceError("offline")) as unload:
            engine.release_local_models()
            self.assertTrue(active.event.is_set())
            unload.assert_called_once_with("lmstudio", "qwen")
            with self.assertRaises(service.ServiceError):
                engine.run("next", {}, "", "", [])

    def test_unload_uses_saved_instance_and_preserves_selection(self):
        entry = {"type": "llm", "key": "qwen", "loaded_instances": [{"id": "instance-42"}]}
        with tempfile.TemporaryDirectory() as root, patch.object(service, "local_json") as local:
            app = service.Application(root, object())
            local.return_value = {"models": [entry]}
            state = app.dispatch("/v1/settings/save", dict(characterId=IDENTITY, provider="lmstudio",
                                                           model="qwen", prompt="persona"))
            local.side_effect = [{"models": [entry]}, {"instance_id": "instance-42"}]
            app.chat.local_targets.add(("lmstudio", "qwen"))
            app.dispatch("/v1/unload", {"characterId": IDENTITY})
            self.assertFalse(app.chat.local_targets)
            local.assert_called_with("lmstudio", {"instance_id": "instance-42"}, path="/api/v1/models/unload")
            self.assertEqual(state["contextKey"], app.state({"characterId": IDENTITY})["contextKey"])

    def test_unload_skips_inactive_and_ambiguous_models(self):
        with patch.object(service, "local_json") as local:
            local.return_value = {"models": [{"name": "other"}]}
            service.unload_model("ollama", "qwen:4b")
            local.assert_called_once_with("ollama", path="/api/ps")
            local.return_value = {"models": [{"key": "qwen", "type": "llm",
                                              "loaded_instances": [{"id": "one"}, {"id": "two"}]}]}
            with self.assertRaises(service.ServiceError):
                service.unload_model("lmstudio", "qwen")
            self.assertEqual(local.call_count, 2)

    def test_unload_blocks_remote_and_generation(self):
        with tempfile.TemporaryDirectory() as root, patch.object(service, "local_json") as local:
            app = service.Application(root, object())
            with self.assertRaises(service.ServiceError):
                app.dispatch("/v1/unload", dict(characterId=IDENTITY, provider="gemini", model="test"))
            app.chat.active = object()
            with self.assertRaises(service.ServiceError):
                app.dispatch("/v1/unload", dict(characterId=IDENTITY, provider="ollama", model="qwen"))
            local.assert_not_called()

    def test_ollama_unload_does_not_generate(self):
        with patch.object(service, "local_json") as local:
            local.side_effect = [{"models": [{"name": "qwen:4b"}]}, {"done": True, "done_reason": "unload"}]
            service.unload_model("ollama", "qwen:4b")
            local.assert_called_with("ollama", {"model": "qwen:4b", "keep_alive": 0, "stream": False},
                                     path="/api/generate")

    def test_text_round_trip_uses_loopback_and_no_keys(self):
        for provider, port, catalog, route, entry, reply in (
            ("lmstudio", 1234, "/api/v1/models", "/v1/chat/completions",
             {"key": "qwen3.5-4b", "type": "llm"},
             {"choices": [{"finish_reason": "stop", "message": {"content": "<think>hidden</think>Hola"}}]}),
            ("ollama", 11434, "/api/tags", "/api/chat", {"name": "qwen3.5:4b"},
             {"done": True, "message": {"content": "Hola", "thinking": "hidden"}})):
            with self.subTest(provider=provider), tempfile.TemporaryDirectory() as root, \
                    patch.object(service.http.client, "HTTPConnection") as connect, \
                    patch.object(service.http.client, "HTTPSConnection", side_effect=AssertionError("remote")):
                connection = connect.return_value
                response = connection.getresponse.return_value
                response.status = 200
                response.read.side_effect = [json.dumps({"models": [entry]}).encode()] * 3 + [json.dumps(reply).encode()]
                app = service.Application(root, object())
                body = {"characterId": IDENTITY, "provider": provider, "prompt": "persona"}
                model = app.dispatch("/v1/models", body)["models"][0]["id"]
                state = app.dispatch("/v1/settings/save", dict(body, model=model))
                self.assertFalse(state["keyStored"])
                history = [{"role":"user", "content":"anterior"}, {"role":"assistant", "content":"respuesta"}]
                result = app.dispatch("/v1/chat", dict(body, requestId=uuid.uuid4().hex, contextKey=state["contextKey"],
                                                       text="mensaje", messages=history))
                self.assertEqual(result["reply"], "Hola")
                self.assertTrue(all(c.args == ("127.0.0.1", port) for c in connect.call_args_list))
                self.assertEqual(connection.request.call_args_list[0].args, ("GET", catalog))
                method, path, raw, headers = connection.request.call_args.args
                self.assertEqual((method, path), ("POST", route))
                self.assertEqual(headers, {"Content-Type": "application/json"})
                payload = json.loads(raw)
                self.assertEqual(payload["messages"][1:-1], history)
                self.assertEqual(payload["messages"][0]["content"], "persona")
                self.assertFalse(payload["stream"])
                self.assertEqual(payload.get("think") if provider == "ollama" else payload["reasoning_effort"],
                                 False if provider == "ollama" else "none")

    def test_exclude_non_chat_and_cloud_models(self):
        for provider, items in (("lmstudio", [{"type":"embedding","key":"embed"}]),
                                ("ollama", [{"name":"qwen:cloud"}, {"name":"foo","remote_host":"example.org"},
                                            {"name":"nomic-embed-text"}])):
            with patch.object(service, "local_json", return_value={"models":items}), self.assertRaises(service.ServiceError):
                service.local_models(provider)

    def test_unavailable_host_and_redirect_are_not_retried(self):
        with patch.object(service.http.client, "HTTPConnection") as connect:
            connection = connect.return_value
            connection.getresponse.return_value.status = 302
            with self.assertRaises(service.ServiceError): service.local_models("lmstudio")
            connection.request.side_effect = ConnectionRefusedError()
            with self.assertRaisesRegex(service.ServiceError, "11434"): service.local_models("ollama")
            self.assertEqual(connection.request.call_count, 2)

    def test_no_local_credential_endpoints(self):
        with tempfile.TemporaryDirectory() as root:
            app = service.Application(root, object())
            for route in ("/v1/credentials/save", "/v1/credentials/delete"):
                with self.assertRaises(service.ServiceError):
                    app.dispatch(route, {"characterId": IDENTITY, "provider": "lmstudio"})


@unittest.skipUnless(sys.platform == "win32", "Windows credential manager")
class WindowsTests(unittest.TestCase):
    def test_fake_credential_round_trip_uses_isolated_target(self):
        vault = service.CredentialVault("DesktopBoni.Tests/" + uuid.uuid4().hex + "/")
        self.addCleanup(vault.delete, "deepseek")
        self.assertEqual(vault.read("deepseek"), "")
        vault.save("deepseek", FAKE_KEY)
        self.assertEqual(vault.read("deepseek"), FAKE_KEY)
        vault.delete("deepseek"); self.assertEqual(vault.read("deepseek"), "")

    def test_subprocess_handshake_and_parent_pipe_shutdown(self):
        with tempfile.TemporaryDirectory() as root:
            process = subprocess.Popen([sys.executable, "-I", "-u", str(Path(__file__).with_name("boni_ai_service.py"))],
                                       stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                       text=True, encoding="utf-8", creationflags=subprocess.CREATE_NO_WINDOW)
            try:
                process.stdin.write(json.dumps({"token": "a" * 48, "dataRoot": root}) + "\n"); process.stdin.flush()
                ready = json.loads(process.stdout.readline())
                self.assertEqual(ready["version"], 1)
                self.assertNotIn("token", ready)
                process.stdin.close()
                self.assertEqual(process.wait(timeout=5), 0)
            finally:
                if process.poll() is None: process.kill(); process.wait(timeout=5)
                process.stdout.close(); process.stderr.close()


if __name__ == "__main__":
    unittest.main()
