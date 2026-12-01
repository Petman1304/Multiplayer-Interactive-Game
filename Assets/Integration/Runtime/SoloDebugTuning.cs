using UnityEngine;

namespace Getaway.Integration
{
    /// <summary>Persistent, Inspector-editable gameplay and Solo Debug autopilot parameters.</summary>
    [CreateAssetMenu(menuName = "Getaway/Solo Debug Tuning", fileName = "SoloDebugTuning")]
    public sealed class SoloDebugTuning : ScriptableObject
    {
        [Header("Shared controls and combat (LAN + Solo Debug)")]
        [Min(0)] public float DriverInputSensitivityMultiplier = 1f;
        [Min(0)] public float MouseAimSensitivityMultiplier = 1f;
        [Min(0)] public float ShooterBalanceInputMultiplier = 1f;
        [Min(.1f)] public float FireIntervalMultiplier = 1f;
        [Min(.01f)] public float DriverLateralAuthority = 8f;
        [Min(.01f)] public float ShooterBalanceAuthority = 2.2f;
        [Min(0)] public float ShieldDurationSeconds = 8f;
        [Min(0)] public float PolicePursuitGainPerSecond = 6f;

        [Header("Driver autopilot")]
        public bool DriverAutopilotEnabled = true;
        [Min(0)] public float DriverCurveCompensation = 1f;
        [Min(0)] public float DriverCenteringGain = 1.2f;
        [Range(.1f, 1f)] public float DriverMaximumSteering = 1f;

        [Header("Shooter autopilot")]
        public bool ShooterAutopilotEnabled = true;
        [Min(0)] public float ShooterBalancePositionGain = 1.2f;
        [Min(0)] public float ShooterBalanceVelocityGain = 1f;
        [Min(0)] public float ShooterMinimumTargetRange = 1f;
        [Min(1)] public float ShooterMaximumTargetRange = 190f;
        [Min(0)] public float ShooterMaximumLateralOffset = 35f;
        [Range(.1f, 1f)] public float PursuingPolicePriority = .65f;
        [Range(0f, 1f)] public float TargetAimHeightFraction = .45f;
        public bool ShooterAutoFire = true;
        public bool ShooterAutoReload = true;
    }
}
