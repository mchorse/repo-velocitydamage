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
        if (!PhysGrabObjectImpactDetector_OnCollisionStay_Patch.IsInCollisionHurtScope)
        {
            return;
        }

        float velocityDistance = PhysGrabObjectImpactDetector_OnCollisionStay_Patch.CurrentRelativeSpeed;

        __0 = VelocityDamage.Instance.ScaleCollisionDamage(__0, velocityDistance);
    }
}