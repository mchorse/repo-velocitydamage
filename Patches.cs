using HarmonyLib;
using System.Reflection;
using UnityEngine;

namespace VelocityDamage;

[HarmonyPatch]
internal static class PhysGrabObjectImpactDetector_OnCollisionStay_Patch
{
    [System.ThreadStatic]
    private static bool _isInCollisionHurtScope;

    [System.ThreadStatic]
    private static float _currentRelativeSpeed;

    internal static bool IsInCollisionHurtScope => _isInCollisionHurtScope;
    internal static float CurrentRelativeSpeed => _currentRelativeSpeed;

    private static MethodBase? TargetMethod()
    {
        var detectorType = AccessTools.TypeByName("PhysGrabObjectImpactDetector");
        
        return detectorType is null ? null : AccessTools.Method(detectorType, "OnCollisionStay", [typeof(Collision)]);
    }

    private static void Prefix(Collision collision)
    {
        _isInCollisionHurtScope = true;
        _currentRelativeSpeed = collision.relativeVelocity.magnitude;
    }

    private static void Finalizer()
    {
        _isInCollisionHurtScope = false;
        _currentRelativeSpeed = 0f;
    }
}

[HarmonyPatch]
internal static class EnemyHealth_Hurt_Patch
{
    private static MethodBase? TargetMethod()
    {
        var enemyHealthType = AccessTools.TypeByName("EnemyHealth");

        return enemyHealthType is null ? null : AccessTools.Method(enemyHealthType, "Hurt", [typeof(int), typeof(Vector3)]);
    }

    private static void Prefix(ref int __0)
    {
        if (PhysGrabObjectImpactDetector_OnCollisionStay_Patch.IsInCollisionHurtScope)
        {
            float velocityDistance = PhysGrabObjectImpactDetector_OnCollisionStay_Patch.CurrentRelativeSpeed;
            __0 = VelocityDamage.Instance.ScaleCollisionDamage(__0, velocityDistance);
            return;
        }

        if (!HurtCollider_EnemyHurt_TumbleScope_Patch.IsInTumbleEnemyHurtScope)
        {
            return;
        }

        float tumbleVelocityDistance = HurtCollider_EnemyHurt_TumbleScope_Patch.CurrentTumbleVelocity;
        __0 = VelocityDamage.Instance.ScaleTumblingPlayerEnemyDamage(__0, tumbleVelocityDistance);
    }
}

[HarmonyPatch]
internal static class HurtCollider_EnemyHurt_TumbleScope_Patch
{
    [System.ThreadStatic]
    private static bool _isInTumbleEnemyHurtScope;

    [System.ThreadStatic]
    private static float _currentTumbleVelocity;

    private static readonly System.Type? PlayerTumbleType = AccessTools.TypeByName("PlayerTumble");
    private static readonly FieldInfo? PlayerTumblePhysGrabObjectField = PlayerTumbleType is null ? null : AccessTools.Field(PlayerTumbleType, "physGrabObject");
    private static readonly PropertyInfo? PhysGrabObjectRbVelocityProperty = AccessTools.Property(AccessTools.TypeByName("PhysGrabObject"), "rbVelocity");
    private static readonly FieldInfo? PhysGrabObjectRbVelocityField = AccessTools.Field(AccessTools.TypeByName("PhysGrabObject"), "rbVelocity");

    internal static bool IsInTumbleEnemyHurtScope => _isInTumbleEnemyHurtScope;
    internal static float CurrentTumbleVelocity => _currentTumbleVelocity;

    private static MethodBase? TargetMethod()
    {
        var hurtColliderType = AccessTools.TypeByName("HurtCollider");
        return hurtColliderType is null ? null : AccessTools.Method(hurtColliderType, "EnemyHurt");
    }

    private static void Prefix(object __instance)
    {
        _isInTumbleEnemyHurtScope = false;
        _currentTumbleVelocity = 0f;

        if (__instance is not Component component || PlayerTumbleType is null)
        {
            return;
        }

        Component tumbleComponent = component.GetComponentInParent(PlayerTumbleType);

        if (tumbleComponent is null)
        {
            return;
        }

        float velocity = 0f;
        object? physGrabObject = PlayerTumblePhysGrabObjectField?.GetValue(tumbleComponent);

        if (physGrabObject is not null)
        {
            object? rbVelocity = PhysGrabObjectRbVelocityProperty?.GetValue(physGrabObject)
                ?? PhysGrabObjectRbVelocityField?.GetValue(physGrabObject);

            if (rbVelocity is Vector3 rbVelocityVector)
            {
                velocity = rbVelocityVector.magnitude;
            }
        }

        _isInTumbleEnemyHurtScope = true;
        _currentTumbleVelocity = velocity;
    }

    private static void Finalizer()
    {
        _isInTumbleEnemyHurtScope = false;
        _currentTumbleVelocity = 0f;
    }
}