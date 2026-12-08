#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEngine;
using CS2Prototype.Core;

namespace CS2Prototype.Editor
{
    public sealed class RoomNetworkContractTests
    {
        [Test]
        public void RulesFingerprintChangesWhenAuthoritySettingChanges()
        {
            var rules = RoomRules.ForPreset(RoomPreset.Competitive, "mirage");
            string before = rules.Fingerprint(); rules.buySeconds++;
            Assert.AreNotEqual(before, rules.Fingerprint());
        }

        [Test]
        public void ProtectedPilotIsExplicitlyOneVsOne()
        {
            Assert.AreEqual(2, RoomRules.ForPreset(RoomPreset.Competitive, "mirage", true).Capacity);
            Assert.IsFalse(RoomRules.TryValidate(RoomRules.ForPreset(RoomPreset.Competitive, "mirage", true), 1, out _, out _));
        }

        [Test]
        public void MovementBudgetRejectsFreezeTeleportAndAcceptsBoundedStep()
        {
            var budget = new RoomMovementBudget(); budget.Reset(0);
            Assert.IsTrue(budget.TryMove(Vector3.zero, new Vector3(.2f, 0, 0), .02, false));
            Assert.IsFalse(budget.TryMove(Vector3.zero, new Vector3(1, 0, 0), .03, true));
            Assert.IsFalse(budget.TryMove(new Vector3(.2f, 0, 0), new Vector3(80, 0, 0), .04, false));
        }

        [Test]
        public void HostActorIngressRejectsNonFiniteHealthByContract()
        {
            var actor = new RoomActorSnapshot { peer = 2, slot = 0, team = "T", name = "x", connected = true, loaded = true,
                health = float.NaN };
            var rules = RoomRules.ForPreset(RoomPreset.Competitive, "mirage");
            Assert.IsFalse(actor.IsValid(rules));
            actor.health = 100;
            Assert.IsTrue(actor.IsValid(rules));
            actor.position = new Vector3(float.PositiveInfinity, 0, 0);
            Assert.IsFalse(actor.IsValid(rules));
        }
    }
}
#endif
