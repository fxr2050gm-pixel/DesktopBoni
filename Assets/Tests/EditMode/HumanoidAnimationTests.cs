using System.IO;
using NUnit.Framework;
using UniGLTF;
using UniVRM10;
using UnityEditor;
using UnityEngine;

namespace DesktopBoni.Tests
{
    public sealed class HumanoidAnimationTests
    {
        [Test]
        public void IdleAndWalkAnimateLocalVrmAndTransitionWithoutMovingRoot()
        {
            string modelPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../jufufu.vrm"));
            if (!File.Exists(modelPath)) { Assert.Ignore("La prueba de integración requiere el VRM local, excluido del repositorio."); }
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animations/Companion.controller");
            Assert.That(controller, Is.Not.Null, "Configurá Idle y Walk antes de ejecutar la prueba.");
            Vrm10Instance instance = null;
            try
            {
                instance = Vrm10.LoadPathAsync(modelPath, canLoadVrm0X: true,
                    controlRigGenerationOption: ControlRigGenerationOption.None, showMeshes: false,
                    awaitCaller: new ImmediateCaller()).GetAwaiter().GetResult();
                Animator animator = instance.GetComponent<Animator>();
                Assert.That(animator.avatar.isValid && animator.avatar.isHuman, Is.True);
                Transform arm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
                Transform thigh = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                Quaternion originalArm = arm.localRotation;
                Vector3 originalPosition = instance.transform.position;
                Quaternion originalRotation = instance.transform.rotation;
                animator.applyRootMotion = false;
                animator.runtimeAnimatorController = controller;
                animator.Rebind();
                animator.Play("Base Layer.Idle", 0, 0);
                animator.Update(0.01f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle"), Is.True);
                Quaternion standingThigh = thigh.localRotation;
                animator.SetBool("IsSitting", true);
                animator.Update(0.01f); animator.Update(0.2f); animator.Update(0.01f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Sit"), Is.True);
                Assert.That(Quaternion.Angle(standingThigh, thigh.localRotation), Is.GreaterThan(20), "Sit debe flexionar las piernas.");
                Assert.That(Vector3.Distance(originalPosition, instance.transform.position), Is.LessThan(0.001f));
                animator.SetBool("IsSitting", false);
                animator.SetBool("IsDragging", true);
                animator.Update(0.01f); animator.Update(0.2f); animator.Update(0.01f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Drag"), Is.True, "El personaje sentado debe poder levantarse con el mouse.");
                animator.SetBool("IsDragging", false);
                animator.SetBool("IsFalling", true);
                animator.Update(0.01f); animator.Update(0.2f); animator.Update(0.01f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Fall"), Is.True);
                animator.SetBool("IsFalling", false);
                animator.Update(0.01f); animator.Update(0.2f); animator.Update(0.01f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle"), Is.True);
                Assert.That(Quaternion.Angle(originalArm, arm.localRotation), Is.GreaterThan(10), "Idle debe abandonar la pose en T.");
                Quaternion idleSpine = spine.localRotation;
                Quaternion idleArm = arm.localRotation;
                animator.Update(0.65f);
                float idleMotion = Quaternion.Angle(idleSpine, spine.localRotation) + Quaternion.Angle(idleArm, arm.localRotation);
                Assert.That(idleMotion, Is.GreaterThan(0.01f), "Idle debe tener movimiento, no ser una pose fija.");

                animator.SetBool("IsWalking", true);
                animator.Update(0.01f);
                animator.Update(0.2f);
                animator.Update(0.01f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Walk"), Is.True);
                Quaternion walkThigh = thigh.localRotation;
                animator.Update(0.3f);
                Assert.That(Quaternion.Angle(walkThigh, thigh.localRotation), Is.GreaterThan(1), "Walk debe mover las piernas.");

                animator.SetBool("IsWalking", false);
                animator.Update(0.01f);
                animator.Update(0.2f);
                animator.Update(0.01f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle"), Is.True);
                Assert.That(Vector3.Distance(originalPosition, instance.transform.position), Is.LessThan(0.001f));
                Assert.That(Quaternion.Angle(originalRotation, instance.transform.rotation), Is.LessThan(0.01f));
                animator.SetBool("IsDragging", true);
                animator.Update(0.01f); animator.Update(0.2f); animator.Update(0.01f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Drag"), Is.True);
                Quaternion heldThigh = thigh.localRotation;
                animator.Update(0.3f);
                Assert.That(Quaternion.Angle(heldThigh, thigh.localRotation), Is.LessThan(0.1f), "La pose de arrastre debe quedar suspendida.");
                animator.SetBool("IsDragging", false);
                animator.SetBool("IsFalling", true);
                animator.Update(0.01f); animator.Update(0.2f); animator.Update(0.01f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Fall"), Is.True);
                animator.SetBool("IsFalling", false);
                animator.Update(0.01f); animator.Update(0.2f); animator.Update(0.01f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle"), Is.True);
            }
            finally
            {
                if (instance != null) { Object.DestroyImmediate(instance.gameObject); }
            }
        }
    }
}
