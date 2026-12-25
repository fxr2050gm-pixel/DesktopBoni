using DesktopBoni.Core;
using DesktopBoni.Window;
using NUnit.Framework;
using UnityEngine;
using Situation = DesktopBoni.Core.SituationalDialogue.Situation;

namespace DesktopBoni.Tests
{
    public sealed class ChatTests
    {
        [Test]
        public void AsideExpiresWithoutSubmittingOrBecomingPartOfConversation()
        {
            var session = new ChatSession();
            int requests = 0;
            session.Submitted += (_, __) => requests++;
            Assert.That(session.TryShowAside("Desde acá se está bien."), Is.True);
            session.Tick(5, false);
            Assert.That(session.BubbleVisible, Is.True);
            session.Tick(1, false);
            Assert.That(session.BubbleVisible, Is.False);
            Assert.That(session.History, Is.Empty);
            Assert.That(requests, Is.Zero);
            session.Submit("Hola");
            Assert.That(session.TryShowAside("Otro texto"), Is.False);
            Assert.That(session.Reply, Is.EqualTo("Respondiendo…"));
        }

        [Test]
        public void BoredomWaitsForInactivityAndOnlySpeaksOnceUntilAnotherInteraction()
        {
            var dialogue = new SituationalDialogue((min, max) => min);
            dialogue.Interacted(0);
            Assert.That(dialogue.Take(Situation.Bored, 299), Is.Null);
            dialogue.Interacted(299);
            Assert.That(dialogue.Take(Situation.Bored, 598), Is.Null);
            string first = dialogue.Take(Situation.Bored, 599);
            Assert.That(first, Is.EqualTo("Mmm… voy a dar una vuelta."));
            Assert.That(dialogue.Take(Situation.Bored, 1500), Is.Null);
            dialogue.Interacted(1500);
            Assert.That(dialogue.Take(Situation.Bored, 1800), Is.Not.EqualTo(first).And.Not.Null);
        }

        [Test]
        public void PatCanFollowAnAutomaticLineAndHasItsOwnCooldown()
        {
            var dialogue = new SituationalDialogue((min, max) => min);
            Assert.That(dialogue.Take(Situation.WindowSeat, 10), Is.EqualTo("Desde acá se está bien."));
            Assert.That(dialogue.Take(Situation.FloorRest, 20), Is.Null);
            Assert.That(dialogue.Take(Situation.HeadPat, 21), Is.EqualTo("Jeje, eso me gustó."));
            Assert.That(dialogue.Take(Situation.HeadPat, 24), Is.Null);
            Assert.That(dialogue.Take(Situation.FloorRest, 66), Is.EqualTo("Un descansito y sigo."));
        }

        [Test]
        public void WindowReactionsCanFollowTheSeatingLineWithoutWaitingForTheAmbientCooldown()
        {
            var dialogue = new SituationalDialogue((min, max) => min);
            Assert.That(dialogue.Take(Situation.WindowSeat, 10), Is.Not.Null);
            Assert.That(dialogue.Take(Situation.WindowLanding, 24), Is.EqualTo("¡Listo! Sigamos."));
            Assert.That(dialogue.Take(Situation.SeatLost, 30), Is.EqualTo("¡Eh, mi asiento!"));
            Assert.That(dialogue.Take(Situation.SeatLost, 35), Is.Null);
            Assert.That(dialogue.Take(Situation.WindowLanding, 50), Is.Null);
            Assert.That(dialogue.Take(Situation.WindowLanding, 70), Is.Not.EqualTo("¡Listo! Sigamos.").And.Not.Null);
        }

        [Test]
        public void WaveAndMonitorDropUseIndependentCooldownsAndLocalVariants()
        {
            var dialogue = new SituationalDialogue((min, max) => min);
            Assert.That(dialogue.Take(Situation.Wave, 1), Is.EqualTo("¡Ey! ¿Me viste?"));
            Assert.That(dialogue.Take(Situation.MonitorDrop, 2), Is.EqualTo("¿Ahora vivimos de este lado?"));
            Assert.That(dialogue.Take(Situation.MonitorDrop, 10), Is.Null);
            Assert.That(dialogue.Take(Situation.MonitorDrop, 12), Is.EqualTo("¡Cambio de pantalla!"));
            Assert.That(dialogue.Take(Situation.Wave, 70), Is.Null);
            Assert.That(dialogue.Take(Situation.Wave, 91), Is.EqualTo("¡Holaaa!"));
        }

        [Test]
        public void EmptyMessagesDoNotCreateHistoryOrReplies()
        {
            var session = new ChatSession();
            Assert.That(session.Submit(" \r\n "), Is.False);
            Assert.That(session.History, Is.Empty);
            Assert.That(session.BubbleVisible, Is.False);
        }

        [Test]
        public void SubmissionPreservesUnicodeAndWaitsForActualReply()
        {
            var session = new ChatSession();
            string id = ""; session.Submitted += (request, _) => id = request;
            Assert.That(session.Submit("  ¡Hola! 日本語 🐯  "), Is.True);
            Assert.That(session.History[0].Author, Is.EqualTo(ChatSession.Speaker.User));
            Assert.That(session.History[0].Text, Is.EqualTo("¡Hola! 日本語 🐯"));
            Assert.That(session.History.Count, Is.EqualTo(1));
            Assert.That(session.Busy, Is.True);
            session.Complete(id, "¡Hola!");
            Assert.That(session.History[1].Author, Is.EqualTo(ChatSession.Speaker.Companion));
            Assert.That(session.History[1].Text, Is.EqualTo("¡Hola!"));
            Assert.That(session.CopyHistory(), Is.EqualTo("¡Hola! 日本語 🐯" + System.Environment.NewLine + System.Environment.NewLine + "¡Hola!"));
            Assert.That(session.Reply, Is.EqualTo("¡Hola!"));
            Assert.That(session.Busy, Is.False);
        }

        [Test]
        public void HoverPausesBubbleTimerAndHistorySurvivesExpiry()
        {
            var session = new ChatSession();
            session.ShowReply("Hola");
            session.Tick(100, true);
            Assert.That(session.BubbleVisible, Is.True);
            session.Tick(9, false);
            Assert.That(session.BubbleVisible, Is.True);
            session.Tick(2, false);
            Assert.That(session.BubbleVisible, Is.False);
            Assert.That(session.History.Count, Is.EqualTo(1));
        }

        [TestCase(24, 10)]
        [TestCase(120, 15)]
        [TestCase(300, 30)]
        [TestCase(600, 55)]
        [TestCase(3000, 60)]
        public void CompletedReplyGetsReadingTimeBasedOnItsFullLength(int length, double duration)
        {
            var session = new ChatSession();
            string requestId = "";
            session.Submitted += (id, _) => requestId = id;
            session.Submit("Hola");
            session.Tick(20, false);
            string reply = new string('a', length);
            session.Complete(requestId, reply);

            session.Tick(duration - 1, false);
            Assert.That(session.BubbleVisible, Is.True);
            session.Tick(1, false);
            Assert.That(session.BubbleVisible, Is.False);
            Assert.That(session.History[1].Text, Is.EqualTo(reply));
        }

        [Test]
        public void PreviewTruncatesWithoutSplittingSurrogatePairs()
        {
            string reply = new string('a', 3000);
            Assert.That(ChatSession.Preview(reply, value => value.Length <= 71), Is.EqualTo(new string('a', 70) + "…"));
            Assert.That(ChatSession.Preview("A🐯B", value => value.Length <= 3), Is.EqualTo("A…"));
        }

        [Test]
        public void HistoryAndMessageLengthAreBounded()
        {
            var session = new ChatSession();
            string id = ""; session.Submitted += (request, _) => id = request;
            session.Submit(new string('a', ChatSession.MaximumMessageLength + 50));
            Assert.That(session.History[0].Text.Length, Is.EqualTo(ChatSession.MaximumMessageLength));
            session.Complete(id, "OK");
            for (int i = 0; i < 150; i++) { session.Submit("mensaje " + i); session.Complete(id, "OK"); }
            Assert.That(session.History.Count, Is.EqualTo(ChatSession.MaximumEntries));
            Assert.That(session.History[session.History.Count - 2].Text, Is.EqualTo("mensaje 149"));
        }

        [Test]
        public void PendingSubmissionCannotExpireOrDuplicateAndCancellationRejectsLateReply()
        {
            var session = new ChatSession(); string id = ""; int sends = 0;
            session.Submitted += (request, _) => { id = request; sends++; };
            session.Submit("hello"); session.Tick(1000, false);
            Assert.That(session.BubbleVisible, Is.True);
            Assert.That(session.Submit("duplicate"), Is.False);
            session.Cancel(); session.Complete(id, "late");
            Assert.That(sends, Is.EqualTo(1));
            Assert.That(session.Reply, Is.Not.EqualTo("late"));
            Assert.That(session.GetContext(id, "key"), Is.Empty);
        }

        [Test]
        public void NewConversationAndModelSwitchDiscardOldRepliesAndKeepCharacterHistoriesSeparate()
        {
            var session = new ChatSession(); string id = "";
            session.Submitted += (request, _) => id = request;
            session.Bind("a"); session.Submit("one");
            string old = id; session.Bind("b"); session.Complete(old, "late");
            Assert.That(session.History, Is.Empty);
            session.Submit("two"); session.Complete(id, "Bob reply");
            session.Bind("a");
            Assert.That(session.History[0].Text, Is.EqualTo("one"));
            Assert.That(session.CopyHistory(), Does.Not.Contain("Bob reply"));
            session.Submit("three"); old = id; session.NewConversation(); session.Complete(old, "late");
            Assert.That(session.History, Is.Empty);
            Assert.That(session.Busy, Is.False);
        }

        [Test]
        public void ContextOnlyContainsCompletedPairsAndResetsWhenConfigurationChanges()
        {
            var session = new ChatSession(); string id = "";
            session.Submitted += (request, _) => id = request;
            session.Submit("failed"); session.Fail(id, "network");
            session.Submit("one"); Assert.That(session.GetContext(id, "config1"), Is.Empty);
            session.Complete(id, "answer"); session.Submit("two");
            var context = session.GetContext(id, "config1");
            Assert.That(context.Length, Is.EqualTo(2));
            Assert.That(context[0].role, Is.EqualTo("user"));
            Assert.That(context[0].content, Is.EqualTo("one"));
            Assert.That(context[1].role, Is.EqualTo("assistant"));
            Assert.That(session.GetContext(id, "config2"), Is.Empty);
        }

        [Test]
        public void ContextIsBoundedByCompleteTurnsAndCharacters()
        {
            var session = new ChatSession(); string id = "";
            session.Submitted += (request, _) => id = request;
            for (int i = 0; i < 30; i++)
            {
                session.Submit(new string('u', 1000)); session.GetContext(id, "config");
                session.Complete(id, new string('a', 1000));
            }
            session.Submit("next"); var context = session.GetContext(id, "config");
            Assert.That(context.Length, Is.EqualTo(12));
            Assert.That(context[0].role, Is.EqualTo("user"));
        }

        [Test]
        public void ConversationRetentionIsBoundedAndGreetingDoesNotEnterContextOrTranscript()
        {
            var session = new ChatSession();
            session.Greet(); Assert.That(session.History, Is.Empty);
            session.Bind("0"); session.ShowReply("old");
            for (int i = 1; i < 9; i++) { session.Bind(i.ToString()); }
            session.Bind("0"); Assert.That(session.History, Is.Empty);
        }

        [TestCase(0, 1920, 1650, 1)]
        [TestCase(-1920, 1920, -1900, 1.5f)]
        [TestCase(0, 1280, 600, 2)]
        [TestCase(0, 480, 200, 1)]
        [TestCase(0, 800, 340, 1)]
        public void ChatFitsWorkAreaAndDoesNotCoverCharacter(float origin, float width, float characterX, float dpi)
        {
            var work = new Rect(origin, 0, width, 1040);
            var character = new Rect(characterX, 650, 150, 380);
            var layout = ChatLayout.Place(work, character, new Vector2(character.center.x, 690), dpi);
            foreach (Rect rect in new[] { layout.Input, layout.Bubble, layout.History })
            {
                Assert.That(rect.xMin, Is.GreaterThanOrEqualTo(work.xMin));
                Assert.That(rect.yMin, Is.GreaterThanOrEqualTo(work.yMin));
                Assert.That(rect.xMax, Is.LessThanOrEqualTo(work.xMax));
                Assert.That(rect.yMax, Is.LessThanOrEqualTo(work.yMax));
                Assert.That(rect.Overlaps(character), Is.False);
            }
            Assert.That(layout.Input.Overlaps(layout.Bubble), Is.False);
            Assert.That(layout.Input.Overlaps(layout.History), Is.False);
        }

        [Test]
        public void SpontaneousBubbleFitsTextAndStaysBesideAvatarAtHighDpi()
        {
            var work = new Rect(-1920, 0, 1920, 1040);
            var character = new Rect(-260, 640, 160, 370);
            var head = new Vector2(-180, 680);
            var shortLine = ChatLayout.PlaceAside(work, character, head, 1.5f, new Vector2(120, 20));
            var wrapped = ChatLayout.PlaceAside(work, character, head, 1.5f, new Vector2(240, 42));
            Assert.That(shortLine.Bubble.size, Is.EqualTo(new Vector2(267, 60)));
            Assert.That(wrapped.Bubble.width, Is.GreaterThan(shortLine.Bubble.width));
            Assert.That(wrapped.Bubble.height, Is.GreaterThan(shortLine.Bubble.height));
            Assert.That(shortLine.Bubble.center.y, Is.EqualTo(head.y));
            Assert.That(shortLine.TailOnRight, Is.True);
            Assert.That(shortLine.Bubble.Overlaps(character), Is.False);
            Assert.That(shortLine.Input, Is.EqualTo(default(Rect)));
        }

        [TestCase(-260, true)]
        [TestCase(-1820, false)]
        public void ReplyBubbleFitsTextAndKeepsInputAndHistoryInPlace(float characterX, bool tailOnRight)
        {
            var work = new Rect(-1920, 0, 1920, 1040);
            var character = new Rect(characterX, 640, 160, 370);
            var initial = ChatLayout.Place(work, character, new Vector2(character.center.x, 680), 1.5f);
            var shortReply = initial.WithReply(new Vector2(50, 20), false);
            var wrapped = initial.WithReply(new Vector2(270, 56), false);
            var clipped = initial.WithReply(new Vector2(500, 300), true);

            Assert.That(shortReply.Bubble.size, Is.EqualTo(new Vector2(228, 81)));
            Assert.That(wrapped.Bubble.width, Is.GreaterThan(shortReply.Bubble.width));
            Assert.That(wrapped.Bubble.height, Is.GreaterThan(shortReply.Bubble.height));
            Assert.That(clipped.Bubble, Is.EqualTo(initial.Bubble));
            foreach (ChatLayout reply in new[] { shortReply, wrapped, clipped })
            {
                Assert.That(reply.TailOnRight, Is.EqualTo(tailOnRight));
                Assert.That(tailOnRight ? reply.Bubble.xMax : reply.Bubble.xMin,
                    Is.EqualTo(tailOnRight ? initial.Bubble.xMax : initial.Bubble.xMin));
                Assert.That(reply.Bubble.Overlaps(character), Is.False);
                Assert.That(reply.Input, Is.EqualTo(initial.Input));
                Assert.That(reply.History, Is.EqualTo(initial.History));
            }
        }

        [Test]
        public void KeyboardFocusSuspendsMovementWithoutChangingPausePreference()
        {
            var state = new DesktopControlState(false);
            state.SetChatFocused(true);
            Assert.That(state.MovementSuspended, Is.True);
            Assert.That(state.WalkingPaused, Is.False);
            state.SetChatFocused(false);
            Assert.That(state.MovementSuspended, Is.False);
            state.Apply(DesktopCommand.ToggleWalk);
            state.SetChatFocused(true); state.SetChatFocused(false);
            Assert.That(state.WalkingPaused, Is.True);
        }
    }
}
