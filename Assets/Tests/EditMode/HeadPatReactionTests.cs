using DesktopBoni.Character;
using NUnit.Framework;
using UniVRM10;

namespace DesktopBoni.Tests
{
    public sealed class HeadPatReactionTests
    {
        private static ExpressionCapability Happy => new ExpressionCapability(ExpressionKey.Happy, false, false, 1, 0);
        private static ExpressionCapability XD => new ExpressionCapability(new ExpressionKey(ExpressionPreset.custom, "XD"), true, false, 1, 0);
        [Test] public void CooldownLastsFiveSecondsAndBlockedAttemptsDoNotExtendIt()
        {
            var reaction = new HeadPatReaction(new[] { Happy, XD });
            Assert.That(reaction.TryBegin(10, 0, out _), Is.True);
            Assert.That(reaction.TryBegin(12, 0, out _), Is.False);
            Assert.That(reaction.TryBegin(14.999, 0, out _), Is.False);
            Assert.That(reaction.TryBegin(15, 0, out _), Is.True);
        }
        [Test] public void RandomChoiceUsesBothHalvesAndCanRepeatAcrossManyCooldowns()
        {
            var reaction = new HeadPatReaction(new[] { Happy, XD });
            for (int i = 0; i < 20; i++)
            {
                Assert.That(reaction.TryBegin(i * 5, i % 2 == 0 ? .1f : .8f, out var selected), Is.True);
                Assert.That(selected.Key, Is.EqualTo(i % 2 == 0 ? Happy.Key : XD.Key));
            }
        }
        [Test] public void MissingXdUsesHappyAndMissingHappyUsesXd()
        {
            Assert.That(new HeadPatReaction(new[] { Happy }).TryBegin(0, .9f, out var selected), Is.True);
            Assert.That(selected.Key, Is.EqualTo(Happy.Key));
            Assert.That(new HeadPatReaction(new[] { XD }).TryBegin(0, .1f, out selected), Is.True);
            Assert.That(selected.Key, Is.EqualTo(XD.Key));
        }
        [Test] public void EmptyBindingsAndUnrelatedCustomsAreNotSubstitutes()
        {
            var empty = new ExpressionCapability(ExpressionKey.Happy, false, false, 0, 0);
            var other = new ExpressionCapability(new ExpressionKey(ExpressionPreset.custom, "hehe"), true, false, 1, 0);
            Assert.That(new HeadPatReaction(new[] { empty, other }).TryBegin(0, .5f, out _), Is.False);
        }
    }
}
