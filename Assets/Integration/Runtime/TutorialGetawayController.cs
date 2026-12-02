using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using Button = UnityEngine.UI.Button;
using Image = UnityEngine.UI.Image;

namespace Getaway.Integration
{
    /// <summary>Self-contained interactive tutorial scene controller for Blind Getaway.</summary>
    [RequireComponent(typeof(IntegratedInput), typeof(IntegratedWorld))]
    public class TutorialGetawayController : MonoBehaviour
    {
        public enum TutorialStep
        {
            Welcome,
            DriverSteer,
            DriverPickups,
            ShooterAimShoot,
            ShooterBalance,
            ShooterPolice,
            Complete
        }

        [Header("UI & Scene")]
        public Button ButtonPrefab;
        public TMP_FontAsset CustomFont;
        public string MainMenuSceneName = "IntegratedGetaway";

        static readonly Color BgDark = new Color32(15, 23, 42, 235);
        static readonly Color BgBackdrop = new Color32(5, 8, 16, 205);
        static readonly Color TextPrimary = new Color32(248, 250, 252, 255);
        static readonly Color TextMuted = new Color32(148, 163, 184, 255);
        static readonly Color AmberAccent = new Color32(245, 158, 11, 255);
        static readonly Color GreenAccent = new Color32(34, 197, 94, 255);
        static readonly Color CyanAccent = new Color32(34, 211, 238, 255);
        static readonly Color RedAccent = new Color32(239, 68, 68, 255);

        IntegratedInput input;
        IntegratedWorld world;
        TMP_FontAsset font;

        TutorialStep step = TutorialStep.Welcome;
        CrewRole selectedRole = CrewRole.Driver;
        RoundState state;
        readonly RoadThreat[] threats = new RoadThreat[GetawayRules.ThreatSlots];
        int nextThreatId = 1;
        float nextShotTime;
        bool paused;

        // Step tracking
        bool steeredLeft, steeredRight, dodgeSpawned, dodgedObstacle;
        bool collectedRepair, collectedShield;
        int targetsDestroyed;
        bool reloadedOnce;
        float balanceHoldSeconds;
        float swayPhase;
        bool policeDefeated;
        float stepCooldown;
        float respawnTimer;
        string feedbackToast = "";
        float feedbackUntil;

        // UI references
        GameObject overlayCard, welcomeHardwareRow;
        TMP_Text overlayTitle, overlaySubtitle, overlayBody;
        Button overlayPrimaryBtn, overlaySecondaryBtn, overlayThirdBtn;
        TMP_Text overlayPrimaryLabel, overlaySecondaryLabel, overlayThirdLabel;
        TMP_InputField welcomePortField, pausePortField;
        TMP_Text welcomeDeviceStatus, pauseDeviceStatus, deviceWarningText;
        Button pauseModeBtn, pauseInvertBtn;
        TMP_Text pauseModeLabel, pauseInvertLabel;

        GameObject hudRoot, pausePanel, navBox, balanceBox, shieldBanner;
        TMP_Text stepBadgeText, taskTitleText, checklistText, controlsHintText;
        TMP_Text hudStatsText, ammoText, balanceText, navText, toastText, shieldText;
        Image balanceFill, shieldFill, damageOverlay;
        Button skipButton;

        CrewRole lastSyncedDetectedRole = CrewRole.None;
        string lastSyncedPort = "";

        void Start()
        {
            input = GetComponent<IntegratedInput>();
            world = GetComponent<IntegratedWorld>();
            world.ExternalSimulation = true;
            world.Initialize(input);

            input.ExternalSession = true;
            input.ExternalDriverView = true;
            input.ExternalPlaying = false;
            input.ExternalMenuOpen = false;
            input.CustomController = true;
            input.Port = PlayerPrefs.GetString("Getaway.Port", "");
            input.SteeringSensitivity = PlayerPrefs.GetFloat("Getaway.SteeringSensitivity", 1f);
            input.SteeringFullScale = PlayerPrefs.GetFloat("Getaway.SteeringScale", 1.57f);
            input.InvertSteering = PlayerPrefs.GetInt("Getaway.InvertSteering", 0) == 1;

            BuildUI();
            EnterStep(TutorialStep.Welcome);
            input.AutoDetectDevice();
        }

        void Update()
        {
            bool typingPort = (welcomePortField != null && welcomePortField.isFocused) || (pausePortField != null && pausePortField.isFocused);
            var keys = Keyboard.current;
            if (keys != null && keys.escapeKey.wasPressedThisFrame && step != TutorialStep.Welcome && step != TutorialStep.Complete)
                TogglePause();

            if (!paused && !typingPort && keys != null)
            {
                if (step != TutorialStep.Welcome && step != TutorialStep.Complete && keys.nKey.wasPressedThisFrame)
                    AdvanceStep();
            }

            input.ExternalMenuOpen = paused || step == TutorialStep.Welcome || step == TutorialStep.Complete;
            input.ExternalPlaying = !paused && step != TutorialStep.Welcome && step != TutorialStep.Complete;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            if (paused || step == TutorialStep.Welcome || step == TutorialStep.Complete)
            {
                if (step == TutorialStep.Welcome)
                {
                    // Gentle scenic cruise in background
                    state.Phase = RoundPhase.Lobby;
                    state.Speed = 14f;
                    state.Distance += state.Speed * dt;
                    state.Elapsed += dt;
                }
                return;
            }

            SimulateTutorial(dt);
        }

        void LateUpdate()
        {
            world.PresentExternal(state, threats);
            RefreshUI();
        }

        void EnterStep(TutorialStep next)
        {
            step = next;
            paused = false;
            if (pausePanel != null) pausePanel.SetActive(false);
            ClearThreats();
            stepCooldown = 0.4f;
            respawnTimer = 0.5f;
            feedbackToast = "";

            state.Phase = next == TutorialStep.Welcome ? RoundPhase.Lobby :
                          next == TutorialStep.Complete ? RoundPhase.Wrecked : RoundPhase.Playing;
            state.Round = 1;
            state.RouteSeed = 7919;
            state.Hull = GetawayRules.MaxHull;
            state.Ammo = GetawayRules.Magazine;
            state.Reserve = 72;
            state.Balance = 100f;
            state.RoofX = 0f;
            state.RoofVelocity = 0f;
            state.TruckX = 0f;
            state.LateralSpeed = 0f;
            state.ShieldTime = 0f;
            state.Invulnerability = 0f;
            state.Pursuit = 0f;
            state.ReloadTime = 0f;
            state.Defeat = DefeatReason.None;
            state.Speed = 20f;

            switch (step)
            {
                case TutorialStep.Welcome:
                    input.ExternalDriverView = true;
                    input.ResetExternalAim();
                    ShowOverlay(
                        "BLIND GETAWAY",
                        "CHOOSE ONE ROLE TO TRAIN",
                        "Select the role you want to practice with your controller:\n\n" +
                        "• <color=#F59E0B>DRIVER (9600 baud)</color>: Turn the Steering Wheel to dodge barricades and collect Repair/Shield packs.\n" +
                        "• <color=#22D3EE>SHOOTER (115200 baud)</color>: Aim & shoot targets, keep roof balance with Gyro tilt, and defend against pursuing police.\n\n" +
                        "Controllers are auto-detected by baud rate, or you can enter a Serial Port below.",
                        "TRAIN DRIVER", () => StartRoleTutorial(CrewRole.Driver),
                        "TRAIN SHOOTER", () => StartRoleTutorial(CrewRole.Shooter),
                        "BACK TO MENU", ReturnToMainMenu, true);
                    break;

                case TutorialStep.DriverSteer:
                    SetTutorialRole(true);
                    input.ResetExternalAim();
                    steeredLeft = false;
                    steeredRight = false;
                    dodgeSpawned = false;
                    dodgedObstacle = false;
                    HideOverlay();
                    break;

                case TutorialStep.DriverPickups:
                    SetTutorialRole(true);
                    state.Hull = 3; // Show partial hull so Repair Pack effect is visible
                    collectedRepair = false;
                    collectedShield = false;
                    respawnTimer = 0.4f;
                    HideOverlay();
                    break;

                case TutorialStep.ShooterAimShoot:
                    SetTutorialRole(false);
                    input.ResetExternalAim(0f, 3f);
                    targetsDestroyed = 0;
                    reloadedOnce = false;
                    state.Ammo = 8;
                    respawnTimer = 0.4f;
                    HideOverlay();
                    if (input.CustomController)
                        ShowToast("Switched to SHOOTER (115200 baud) — Press [C] to calibrate gyro!", CyanAccent);
                    break;

                case TutorialStep.ShooterBalance:
                    SetTutorialRole(false);
                    input.ResetExternalAim(0f, 3f);
                    balanceHoldSeconds = 0f;
                    swayPhase = 0f;
                    state.Balance = 75f;
                    state.RoofX = 0.85f;
                    HideOverlay();
                    break;

                case TutorialStep.ShooterPolice:
                    SetTutorialRole(false);
                    input.ResetExternalAim(0f, 3f);
                    policeDefeated = false;
                    state.Pursuit = 20f;
                    SpawnPoliceBehind();
                    HideOverlay();
                    break;

                case TutorialStep.Complete:
                    SetTutorialRole(selectedRole == CrewRole.Driver);
                    bool wasDriver = selectedRole == CrewRole.Driver;
                    ShowOverlay(
                        wasDriver ? "DRIVER TRAINING COMPLETE!" : "SHOOTER TRAINING COMPLETE!",
                        "YOU ARE READY FOR THE GETAWAY",
                        wasDriver
                            ? "Great job! You have mastered the <color=#F59E0B>Driver</color> role:\n\n" +
                              "• Steering through bends & dodging obstacles\n" +
                              "• Collecting Repair Packs (+1 Hull) and Shield Packs\n\n" +
                              "Head back to the Main Menu to play, or choose another role to practice."
                            : "Great job! You have mastered the <color=#22D3EE>Shooter</color> role:\n\n" +
                              "• Aiming, firing & reloading\n" +
                              "• Keeping roof balance with Gyro tilt\n" +
                              "• Reading Navigation Cues & defeating pursuing police with 180° Rear Zoom\n\n" +
                              "Head back to the Main Menu to play, or choose another role to practice.",
                        "MAIN MENU", ReturnToMainMenu,
                        "CHOOSE ROLE", () => EnterStep(TutorialStep.Welcome),
                        null, null, false);
                    break;
            }
        }

        void SimulateTutorial(float dt)
        {
            state.Elapsed += dt;
            if (stepCooldown > 0) stepCooldown -= dt;
            state.Invulnerability = Mathf.Max(0f, state.Invulnerability - dt);
            state.ShieldTime = Mathf.Max(0f, state.ShieldTime - dt);

            var route = GetawayRules.Route;
            var tuning = input.Tuning;
            float driverAuthority = tuning != null ? Mathf.Max(.01f, tuning.DriverLateralAuthority) : 8f;
            float shooterAuthority = tuning != null ? Mathf.Max(.01f, tuning.ShooterBalanceAuthority) : 2.2f;
            float fireInterval = GetawayRules.FireInterval * (tuning != null ? Mathf.Max(.1f, tuning.FireIntervalMultiplier) : 1f);

            // Target speed per step (comfortable pace for learning)
            float targetSpeed = step == TutorialStep.ShooterBalance ? 26f : 22f;
            state.Speed = Mathf.MoveTowards(state.Speed, targetSpeed, dt * 8f);

            // Steering & Roof Walking
            float steerInput = input.ViewingDriver
                ? input.ExternalSteering
                : IntegratedInput.ComputeAutoDriverSteering(state, tuning);

            float walkInput = input.ViewingDriver
                ? IntegratedInput.ComputeAutoShooterBalance(state, tuning)
                : input.ExternalWalking;

            double previousDistance = state.Distance;
            float previousTruckX = state.TruckX;
            state.Steering = steerInput;
            float previousLateral = state.LateralSpeed;
            state.LateralSpeed = Mathf.MoveTowards(state.LateralSpeed, state.Steering * driverAuthority, dt * 22f);

            float roadShift = route != null
                ? RouteGeometry.CurveDrift(route, state.Distance, state.Speed) * dt
                : GetawayRules.RoadOffset(state.Distance, state.Speed * dt);

            state.TruckX += state.LateralSpeed * dt - roadShift;
            float lateralLimit = route != null ? RouteGeometry.TruckLateralLimit(route, state.Distance) : GetawayRules.MaxTruckCenterX;
            if (Mathf.Abs(state.TruckX) > lateralLimit)
            {
                state.TruckX = Mathf.Clamp(state.TruckX, -lateralLimit, lateralLimit);
                state.LateralSpeed = 0f;
            }

            // Roof balance physics
            float jolt = state.LateralSpeed - previousLateral;
            float curvePush = route != null
                ? -Mathf.Clamp(route.Sample(state.Distance).Curvature * state.Speed * state.Speed, -14f, 14f) * .075f
                : 0f;

            if (step == TutorialStep.ShooterBalance)
            {
                swayPhase += dt * 1.35f;
                curvePush += Mathf.Sin(swayPhase) * 1.15f;
            }

            state.RoofVelocity -= jolt * .095f;
            state.RoofVelocity = Mathf.MoveTowards(state.RoofVelocity, curvePush, dt * 1.4f);
            state.RoofX += (walkInput * shooterAuthority + state.RoofVelocity) * dt;

            if (step == TutorialStep.ShooterBalance)
            {
                float strain = Mathf.Abs(state.RoofX) > GetawayRules.RoofHalfWidth * .7f ? 18f : 0f;
                state.Balance = Mathf.Clamp(state.Balance + dt * (strain > 0 ? -strain : 15f) - Mathf.Abs(jolt) * .5f, 0f, 100f);
                if (Mathf.Abs(state.RoofX) > GetawayRules.RoofHalfWidth + .15f || state.Balance <= 0f)
                {
                    state.RoofX = 0f;
                    state.RoofVelocity = 0f;
                    state.Balance = 75f;
                    ShowToast("Lost balance! Use A / D to stay centered on the roof.", RedAccent);
                }
            }
            else
            {
                // Keep shooter safely balanced during non-balance steps
                state.RoofX = Mathf.MoveTowards(state.RoofX, 0f, dt * 2f);
                state.Balance = Mathf.MoveTowards(state.Balance, 100f, dt * 20f);
            }

            // Reload & Shooting
            if (!input.ViewingDriver)
            {
                if (input.ExternalReloadPressed && state.ReloadTime <= 0f && state.Ammo < GetawayRules.Magazine && state.Reserve > 0)
                {
                    state.ReloadTime = 1.8f;
                    reloadedOnce = true;
                }
                if (state.ReloadTime > 0f)
                {
                    state.ReloadTime = Mathf.Max(0f, state.ReloadTime - dt);
                    if (state.ReloadTime == 0f)
                    {
                        int rounds = Mathf.Min(GetawayRules.Magazine - state.Ammo, state.Reserve);
                        state.Ammo += rounds;
                        state.Reserve -= rounds;
                        ShowToast("Magazine reloaded!", GreenAccent);
                    }
                }
                state.Yaw = input.AimCameraYaw;
                state.Pitch = input.AimPitch;

                if (input.ExternalFire && Time.unscaledTime >= nextShotTime && state.ReloadTime <= 0f)
                {
                    if (state.Ammo > 0)
                    {
                        nextShotTime = Time.unscaledTime + fireInterval;
                        FireTutorialShot();
                        if (state.Ammo == 0 && state.Reserve > 0)
                        {
                            state.ReloadTime = 1.8f;
                            reloadedOnce = true;
                        }
                    }
                    else if (state.Reserve > 0)
                    {
                        state.ReloadTime = 1.8f;
                        reloadedOnce = true;
                    }
                }
            }

            state.Distance += state.Speed * dt;

            // Update threats & collisions
            UpdateThreats(route, previousDistance, previousTruckX, dt);

            // Step-specific progression logic
            UpdateStepLogic(dt);
        }

        void UpdateStepLogic(float dt)
        {
            switch (step)
            {
                case TutorialStep.DriverSteer:
                    if (input.ExternalSteering < -0.25f) steeredLeft = true;
                    if (input.ExternalSteering > 0.25f) steeredRight = true;

                    if (steeredLeft && steeredRight && !dodgeSpawned && !dodgedObstacle)
                    {
                        dodgeSpawned = true;
                        float lane = Mathf.Clamp(state.TruckX, -4.5f, 4.5f);
                        SpawnThreat(ThreatKind.Barricade, state.Distance + 85f, lane, 0f, 1);
                        ShowToast("Obstacle ahead! Steer into another lane to dodge.", AmberAccent);
                    }

                    if (steeredLeft && steeredRight && dodgedObstacle && stepCooldown <= 0f)
                        EnterStep(TutorialStep.DriverPickups);
                    break;

                case TutorialStep.DriverPickups:
                    respawnTimer -= dt;
                    if (respawnTimer <= 0f)
                    {
                        if (!collectedRepair && !HasActiveKind(ThreatKind.Repair))
                        {
                            SpawnThreat(ThreatKind.Repair, state.Distance + 75f, -2.5f, 0f, 1);
                            respawnTimer = 2.5f;
                        }
                        else if (collectedRepair && !collectedShield && !HasActiveKind(ThreatKind.ShieldPack))
                        {
                            SpawnThreat(ThreatKind.ShieldPack, state.Distance + 75f, 2.5f, 0f, 1);
                            respawnTimer = 2.5f;
                        }
                    }
                    if (collectedRepair && collectedShield && stepCooldown <= 0f)
                        EnterStep(TutorialStep.Complete);
                    break;

                case TutorialStep.ShooterAimShoot:
                    respawnTimer -= dt;
                    if (targetsDestroyed < 2 && respawnTimer <= 0f && CountActiveShootables() == 0)
                    {
                        ThreatKind kind = targetsDestroyed == 0 ? ThreatKind.Barricade : ThreatKind.Traffic;
                        float lane = targetsDestroyed == 0 ? 0f : 3f;
                        float speed = kind == ThreatKind.Traffic ? 14f : 0f;
                        int hp = kind == ThreatKind.Traffic ? 2 : 1;
                        SpawnThreat(kind, state.Distance + 65f, lane, speed, hp);
                        respawnTimer = 1.5f;
                    }
                    if (targetsDestroyed >= 2 && reloadedOnce && state.ReloadTime <= 0f && stepCooldown <= 0f)
                        EnterStep(TutorialStep.ShooterBalance);
                    break;

                case TutorialStep.ShooterBalance:
                    if (state.Balance >= 60f && Mathf.Abs(state.RoofX) < GetawayRules.RoofHalfWidth * 0.65f)
                        balanceHoldSeconds += dt;
                    else
                        balanceHoldSeconds = Mathf.Max(0f, balanceHoldSeconds - dt * 0.5f);

                    if (balanceHoldSeconds >= 3.0f && stepCooldown <= 0f)
                        EnterStep(TutorialStep.ShooterPolice);
                    break;

                case TutorialStep.ShooterPolice:
                    if (!policeDefeated && !HasActiveKind(ThreatKind.Police))
                    {
                        respawnTimer -= dt;
                        if (respawnTimer <= 0f)
                        {
                            SpawnPoliceBehind();
                            respawnTimer = 1.5f;
                        }
                    }
                    if (policeDefeated && stepCooldown <= 0f)
                        EnterStep(TutorialStep.Complete);
                    break;
            }
        }

        void UpdateThreats(RouteDefinition route, double previousDistance, float previousTruckX, float dt)
        {
            for (int i = 0; i < threats.Length; i++)
            {
                if (!threats[i].Active) continue;
                var before = threats[i];
                var t = before;
                t.Age += dt;

                if (t.Kind == ThreatKind.Police)
                {
                    double desiredDist = state.Distance - 34f;
                    t.RouteDistance = Mathf.MoveTowards((float)t.RouteDistance, (float)desiredDist, (state.Speed + 14f) * dt);
                    t.LaneOffset = Mathf.MoveTowards(t.LaneOffset, state.TruckX * 0.5f, 4f * dt);
                    state.Pursuit = Mathf.Min(100f, state.Pursuit + dt * 3f);
                }
                else
                {
                    t.RouteDistance += t.Speed * dt;
                }

                bool crossed = route != null
                    ? RouteGeometry.CrossesTruck(route, before, t, previousDistance, state.Distance, previousTruckX, state.TruckX)
                    : GetawayRules.CrossesTruck(t, (float)(before.RouteDistance - previousDistance), state.TruckX, previousTruckX);

                if (crossed && t.Kind != ThreatKind.Police)
                {
                    if (t.Kind == ThreatKind.Repair)
                    {
                        state.Hull = Mathf.Min(GetawayRules.MaxHull, state.Hull + 1);
                        state.Reserve = Mathf.Min(120, state.Reserve + 24);
                        collectedRepair = true;
                        world.PlayPickup();
                        ShowToast("Repair Pack collected! +1 Hull & +24 Reserve Ammo.", GreenAccent);
                        t.Active = false;
                    }
                    else if (t.Kind == ThreatKind.ShieldPack)
                    {
                        state.ShieldTime = 8f;
                        collectedShield = true;
                        world.PlayPickup();
                        ShowToast("Shield Pack collected! Temporary damage protection active.", CyanAccent);
                        t.Active = false;
                    }
                    else
                    {
                        if (state.ShieldTime <= 0f && state.Invulnerability <= 0f)
                        {
                            IntegratedWorld.LastCrashKind = t.Kind;
                            state.Hull = Mathf.Max(2, state.Hull - 1);
                            state.Invulnerability = 1.0f;
                            ShowToast("Hit obstacle! Steer into an open lane next time.", RedAccent);
                        }
                        t.Active = false;
                        if (step == TutorialStep.DriverSteer && dodgeSpawned)
                        {
                            dodgeSpawned = false; // Respawn another obstacle to practice dodging cleanly
                        }
                    }
                }
                else if (t.RouteDistance < state.Distance - 24f && t.Kind != ThreatKind.Police)
                {
                    if (step == TutorialStep.DriverSteer && t.Kind == ThreatKind.Barricade && dodgeSpawned)
                    {
                        dodgedObstacle = true;
                        ShowToast("Clean dodge!", GreenAccent);
                    }
                    t.Active = false;
                }
                else if (step == TutorialStep.ShooterAimShoot && t.RouteDistance < state.Distance + 12f && !GetawayRules.IsPickup(t.Kind))
                {
                    // Keep shootable targets in front of the truck during ShooterAimShoot
                    t.RouteDistance = state.Distance + 55f;
                }

                threats[i] = t;
            }
        }

        void FireTutorialShot()
        {
            state.Ammo = Mathf.Max(0, state.Ammo - 1);
            state.Shots++;
            var route = GetawayRules.Route;
            Vector3 muzzle = route != null
                ? RouteGeometry.Muzzle(route, state.Distance, state.TruckX, state.RoofX)
                : GetawayRules.Muzzle(state.TruckX, state.RoofX);
            Quaternion truckRot = route != null ? route.Sample(state.Distance).Rotation : Quaternion.identity;
            Ray ray = new Ray(muzzle, truckRot * GetawayRules.Direction(state.Yaw, state.Pitch));

            int hitIndex = -1;
            float bestDist = 190f;
            for (int i = 0; i < threats.Length; i++)
            {
                if (!threats[i].Active || GetawayRules.IsPickup(threats[i].Kind)) continue;
                bool hit = route != null
                    ? RouteGeometry.Raycast(route, threats[i], state.Distance, ray, out float dist)
                    : GetawayRules.ThreatBounds(GetawayRules.PresentedThreat(threats[i], state.Distance)).IntersectRay(ray, out dist);
                if (hit && dist > 0f && dist < bestDist)
                {
                    bestDist = dist;
                    hitIndex = i;
                }
            }

            Vector3 impact = ray.GetPoint(bestDist);
            world.ShowShot(muzzle, impact, hitIndex >= 0, state.Distance);

            if (hitIndex >= 0)
            {
                state.Hits++;
                var target = threats[hitIndex];
                target.Health--;
                if (target.Health <= 0)
                {
                    target.Active = false;
                    if (target.Kind == ThreatKind.Police)
                    {
                        policeDefeated = true;
                        state.PoliceDefeated++;
                        state.Pursuit = Mathf.Max(0f, state.Pursuit - 20f);
                        ShowToast("Police car neutralized!", GreenAccent);
                    }
                    else
                    {
                        targetsDestroyed++;
                        ShowToast($"Target destroyed! ({targetsDestroyed}/2)", GreenAccent);
                    }
                }
                threats[hitIndex] = target;
            }
        }

        void SpawnPoliceBehind()
        {
            SpawnThreat(ThreatKind.Police, state.Distance - 38f, 0f, state.Speed, 6);
        }

        void SpawnThreat(ThreatKind kind, double routeDistance, float laneOffset, float speed, int health)
        {
            for (int i = 0; i < threats.Length; i++)
            {
                if (threats[i].Active) continue;
                threats[i] = new RoadThreat
                {
                    Id = nextThreatId++,
                    Active = true,
                    Kind = kind,
                    RouteDistance = routeDistance,
                    LaneOffset = laneOffset,
                    StartLane = laneOffset,
                    TargetLane = laneOffset,
                    Speed = speed,
                    Health = health,
                    Phase = kind == ThreatKind.Police ? ThreatPhase.Pursuing : ThreatPhase.Cruise
                };
                return;
            }
        }

        bool HasActiveKind(ThreatKind kind)
        {
            for (int i = 0; i < threats.Length; i++)
                if (threats[i].Active && threats[i].Kind == kind) return true;
            return false;
        }

        int CountActiveShootables()
        {
            int count = 0;
            for (int i = 0; i < threats.Length; i++)
                if (threats[i].Active && !GetawayRules.IsPickup(threats[i].Kind)) count++;
            return count;
        }

        void ClearThreats()
        {
            for (int i = 0; i < threats.Length; i++) threats[i] = default;
        }

        void TogglePause()
        {
            paused = !paused;
            if (pausePanel != null) pausePanel.SetActive(paused);
        }

        void StartRoleTutorial(CrewRole role)
        {
            selectedRole = role;
            EnterStep(role == CrewRole.Driver ? TutorialStep.DriverSteer : TutorialStep.ShooterAimShoot);
        }

        void AdvanceStep()
        {
            if (selectedRole == CrewRole.Driver)
            {
                if (step == TutorialStep.DriverSteer) EnterStep(TutorialStep.DriverPickups);
                else if (step == TutorialStep.DriverPickups) EnterStep(TutorialStep.Complete);
            }
            else
            {
                if (step == TutorialStep.ShooterAimShoot) EnterStep(TutorialStep.ShooterBalance);
                else if (step == TutorialStep.ShooterBalance) EnterStep(TutorialStep.ShooterPolice);
                else if (step == TutorialStep.ShooterPolice) EnterStep(TutorialStep.Complete);
            }
        }

        void SetTutorialRole(bool driverView)
        {
            input.ExternalDriverView = driverView;
            if (!input.CustomController) return;
            CrewRole targetRole = driverView ? CrewRole.Driver : CrewRole.Shooter;
            if (input.DetectedRole == targetRole && input.HasFreshSample) return;
            input.AutoDetectDevice(targetRole);
        }

        void ConnectFromField(TMP_InputField field)
        {
            if (field != null) input.Port = field.text.Trim();
            PlayerPrefs.SetString("Getaway.Port", input.Port);
            PlayerPrefs.Save();
            if (welcomePortField != null && welcomePortField != field) welcomePortField.SetTextWithoutNotify(input.Port);
            if (pausePortField != null && pausePortField != field) pausePortField.SetTextWithoutNotify(input.Port);
            input.ChangeMode(true);
            input.ConnectDevice();
        }

        void ToggleInputMode()
        {
            input.ChangeMode(!input.CustomController);
            PlayerPrefs.SetInt("Getaway.Custom", input.CustomController ? 1 : 0);
            PlayerPrefs.Save();
            if (input.CustomController && !string.IsNullOrWhiteSpace(input.Port))
                input.ConnectDevice();
        }

        void ToggleInvertSteering()
        {
            input.InvertSteering = !input.InvertSteering;
            PlayerPrefs.SetInt("Getaway.InvertSteering", input.InvertSteering ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void ReturnToMainMenu()
        {
            input.DisconnectDevice();
            input.ReleaseCursor();
            SceneManager.LoadScene(MainMenuSceneName);
        }

        void ShowToast(string message, Color color)
        {
            feedbackToast = message;
            feedbackUntil = Time.unscaledTime + 2.8f;
            if (toastText != null) toastText.color = color;
        }

        #region UI Construction & Refresh
        void BuildUI()
        {
            font = CustomFont != null ? CustomFont : Resources.Load<TMP_FontAsset>("GameFont SDF");

            var canvasGo = new GameObject("TutorialCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 120;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            // Damage flash overlay
            var dmgGo = new GameObject("DamageOverlay", typeof(RectTransform), typeof(Image));
            dmgGo.transform.SetParent(canvasGo.transform, false);
            Stretch((RectTransform)dmgGo.transform);
            damageOverlay = dmgGo.GetComponent<Image>();
            damageOverlay.color = Color.clear;
            damageOverlay.raycastTarget = false;

            // Active HUD root
            hudRoot = new GameObject("TutorialHUD", typeof(RectTransform));
            hudRoot.transform.SetParent(canvasGo.transform, false);
            Stretch((RectTransform)hudRoot.transform);

            // Top-left: Step & Checklist card
            var taskCard = Card(hudRoot.transform, "TaskCard", new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(28, -28), new Vector2(540, 200), AmberAccent);
            stepBadgeText = MakeText(taskCard.transform, "STEP 1 / 5", 15, FontStyles.Bold, AmberAccent, TextAlignmentOptions.Left);
            Place(stepBadgeText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(-36, 24));
            taskTitleText = MakeText(taskCard.transform, "Task Title", 24, FontStyles.Bold, TextPrimary, TextAlignmentOptions.Left);
            Place(taskTitleText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -42), new Vector2(-36, 32));
            checklistText = MakeText(taskCard.transform, "", 18, FontStyles.Normal, TextPrimary, TextAlignmentOptions.TopLeft);
            Place(checklistText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -80), new Vector2(-36, 108));
            checklistText.lineSpacing = 6f;

            // Top-right: Skip button & Stats
            skipButton = MakeButton(hudRoot.transform, "SKIP STEP [N]", new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-28, -28), new Vector2(210, 48), AdvanceStep);
            hudStatsText = MakeText(hudRoot.transform, "HULL 5/5  |  0 m", 18, FontStyles.Bold, TextPrimary, TextAlignmentOptions.Right);
            Place(hudStatsText.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-28, -90), new Vector2(420, 32));

            // Top-center: Navigation Cue Box (Shooter only in step 6)
            navBox = Card(hudRoot.transform, "NavigatorBox", new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -28), new Vector2(380, 96), CyanAccent);
            var navHeader = MakeText(navBox.transform, "SHOOTER NAVIGATION CUE", 13, FontStyles.Bold, CyanAccent, TextAlignmentOptions.Center);
            Place(navHeader.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -12), new Vector2(340, 20));
            navText = MakeText(navBox.transform, "STRAIGHT AHEAD", 22, FontStyles.Bold, TextPrimary, TextAlignmentOptions.Center);
            Place(navText.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(340, 44));
            navBox.SetActive(false);

            // Bottom-center: Shield active banner
            shieldBanner = Card(hudRoot.transform, "ShieldBanner", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 145), new Vector2(340, 56), CyanAccent);
            shieldText = MakeText(shieldBanner.transform, "SHIELD ACTIVE: 8.0s", 18, FontStyles.Bold, CyanAccent, TextAlignmentOptions.Center);
            Place(shieldText.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(310, 24));
            var shieldBg = new GameObject("ShieldBarBg", typeof(RectTransform), typeof(Image));
            shieldBg.transform.SetParent(shieldBanner.transform, false);
            Place((RectTransform)shieldBg.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 12), new Vector2(280, 10));
            shieldBg.GetComponent<Image>().color = new Color32(30, 41, 59, 255);
            var shieldFillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            shieldFillGo.transform.SetParent(shieldBg.transform, false);
            Stretch((RectTransform)shieldFillGo.transform);
            shieldFill = shieldFillGo.GetComponent<Image>();
            shieldFill.color = CyanAccent;
            shieldFill.type = Image.Type.Filled;
            shieldFill.fillMethod = Image.FillMethod.Horizontal;
            shieldBanner.SetActive(false);

            // Bottom-right: Balance & Ammo
            balanceBox = Card(hudRoot.transform, "ShooterStatusBox", new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-28, 28), new Vector2(320, 118), CyanAccent);
            ammoText = MakeText(balanceBox.transform, "AMMO 12 / 72", 20, FontStyles.Bold, TextPrimary, TextAlignmentOptions.Right);
            Place(ammoText.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(280, 28));
            balanceText = MakeText(balanceBox.transform, "BALANCE 100%", 16, FontStyles.Bold, TextMuted, TextAlignmentOptions.Left);
            Place(balanceText.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 44), new Vector2(280, 24));
            var balBg = new GameObject("BalBg", typeof(RectTransform), typeof(Image));
            balBg.transform.SetParent(balanceBox.transform, false);
            Place((RectTransform)balBg.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 20), new Vector2(280, 14));
            balBg.GetComponent<Image>().color = new Color32(30, 41, 59, 255);
            var balFillGo = new GameObject("BalFill", typeof(RectTransform), typeof(Image));
            balFillGo.transform.SetParent(balBg.transform, false);
            Stretch((RectTransform)balFillGo.transform);
            balanceFill = balFillGo.GetComponent<Image>();
            balanceFill.color = GreenAccent;
            balanceFill.type = Image.Type.Filled;
            balanceFill.fillMethod = Image.FillMethod.Horizontal;

            // Bottom-center: Controls hint, device warning & feedback toast
            deviceWarningText = MakeText(hudRoot.transform, "", 18, FontStyles.Bold, RedAccent, TextAlignmentOptions.Center);
            Place(deviceWarningText.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -138), new Vector2(900, 32));
            toastText = MakeText(hudRoot.transform, "", 22, FontStyles.Bold, AmberAccent, TextAlignmentOptions.Center);
            Place(toastText.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 96), new Vector2(820, 36));
            controlsHintText = MakeText(hudRoot.transform, "", 17, FontStyles.Bold, TextMuted, TextAlignmentOptions.Center);
            Place(controlsHintText.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 34), new Vector2(1050, 42));

            // Full-screen Overlay Card (Welcome / Complete)
            var backdrop = new GameObject("OverlayBackdrop", typeof(RectTransform), typeof(Image));
            backdrop.transform.SetParent(canvasGo.transform, false);
            Stretch((RectTransform)backdrop.transform);
            backdrop.GetComponent<Image>().color = BgBackdrop;
            overlayCard = backdrop;

            var centerCard = Card(backdrop.transform, "CenterCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880, 620), AmberAccent);
            overlayTitle = MakeText(centerCard.transform, "BLIND GETAWAY", 42, FontStyles.Bold, TextPrimary, TextAlignmentOptions.Center);
            Place(overlayTitle.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -32), new Vector2(780, 52));
            overlaySubtitle = MakeText(centerCard.transform, "CUSTOM CONTROLLER CO-OP TUTORIAL", 18, FontStyles.Bold, AmberAccent, TextAlignmentOptions.Center);
            Place(overlaySubtitle.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -86), new Vector2(780, 28));
            overlayBody = MakeText(centerCard.transform, "", 21, FontStyles.Normal, TextPrimary, TextAlignmentOptions.TopLeft);
            Place(overlayBody.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -124), new Vector2(780, 240));
            overlayBody.lineSpacing = 7f;

            // Welcome Custom Controller setup bar
            welcomeHardwareRow = new GameObject("WelcomeHardwareRow", typeof(RectTransform));
            welcomeHardwareRow.transform.SetParent(centerCard.transform, false);
            Place((RectTransform)welcomeHardwareRow.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 152), new Vector2(780, 114));
            welcomePortField = MakeInputField(welcomeHardwareRow.transform, "COM3 / Auto", input.Port, new Vector2(-265, 22), new Vector2(220, 48));
            MakeButton(welcomeHardwareRow.transform, "AUTO-DETECT", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-50, 22), new Vector2(180, 48), () =>
            {
                input.ChangeMode(true);
                input.AutoDetectDevice();
            });
            MakeButton(welcomeHardwareRow.transform, "CONNECT", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(130, 22), new Vector2(150, 48), () => ConnectFromField(welcomePortField));
            MakeButton(welcomeHardwareRow.transform, "CALIBRATE [C]", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(295, 22), new Vector2(160, 48), () => input.Calibrate());
            welcomeDeviceStatus = MakeText(welcomeHardwareRow.transform, "Scanning serial ports…", 16, FontStyles.Bold, CyanAccent, TextAlignmentOptions.Center);
            Place(welcomeDeviceStatus.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 4), new Vector2(760, 28));

            overlayPrimaryBtn = MakeButton(centerCard.transform, "TRAIN DRIVER", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-250, 38), new Vector2(230, 56), null);
            overlayPrimaryLabel = overlayPrimaryBtn.GetComponentInChildren<TMP_Text>();
            overlaySecondaryBtn = MakeButton(centerCard.transform, "TRAIN SHOOTER", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 38), new Vector2(230, 56), null);
            overlaySecondaryLabel = overlaySecondaryBtn.GetComponentInChildren<TMP_Text>();
            overlayThirdBtn = MakeButton(centerCard.transform, "BACK TO MENU", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(250, 38), new Vector2(230, 56), null);
            overlayThirdLabel = overlayThirdBtn.GetComponentInChildren<TMP_Text>();

            // Pause & Hardware Settings Panel (Esc)
            pausePanel = new GameObject("PauseBackdrop", typeof(RectTransform), typeof(Image));
            pausePanel.transform.SetParent(canvasGo.transform, false);
            Stretch((RectTransform)pausePanel.transform);
            pausePanel.GetComponent<Image>().color = BgBackdrop;
            var pauseCard = Card(pausePanel.transform, "PauseCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640, 560), AmberAccent);
            var pauseTitle = MakeText(pauseCard.transform, "TUTORIAL & CONTROLLER", 28, FontStyles.Bold, TextPrimary, TextAlignmentOptions.Center);
            Place(pauseTitle.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -28), new Vector2(560, 38));

            pausePortField = MakeInputField(pauseCard.transform, "COM3 / Auto", input.Port, new Vector2(-170, 160), new Vector2(210, 48));
            MakeButton(pauseCard.transform, "AUTO-DETECT", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(25, 160), new Vector2(160, 48), () =>
            {
                input.ChangeMode(true);
                input.AutoDetectDevice(step == TutorialStep.Welcome ? null : selectedRole);
            });
            MakeButton(pauseCard.transform, "CONNECT", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(195, 160), new Vector2(150, 48), () => ConnectFromField(pausePortField));
            pauseDeviceStatus = MakeText(pauseCard.transform, "Not connected", 15, FontStyles.Bold, CyanAccent, TextAlignmentOptions.Center);
            Place(pauseDeviceStatus.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 114), new Vector2(560, 26));

            pauseModeBtn = MakeButton(pauseCard.transform, "MODE: CUSTOM CONTROLLER", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-120, 64), new Vector2(260, 46), ToggleInputMode);
            pauseModeLabel = pauseModeBtn.GetComponentInChildren<TMP_Text>();
            pauseInvertBtn = MakeButton(pauseCard.transform, "INVERT STEER: OFF", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(140, 64), new Vector2(220, 46), ToggleInvertSteering);
            pauseInvertLabel = pauseInvertBtn.GetComponentInChildren<TMP_Text>();
            MakeButton(pauseCard.transform, "CALIBRATE [C]", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 8), new Vector2(300, 46), () => input.Calibrate());

            MakeButton(pauseCard.transform, "RESUME", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-130, -56), new Vector2(240, 48), TogglePause);
            MakeButton(pauseCard.transform, "SKIP STEP", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(130, -56), new Vector2(240, 48), () => { TogglePause(); AdvanceStep(); });
            MakeButton(pauseCard.transform, "RESTART TUTORIAL", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-130, -118), new Vector2(240, 48), () => EnterStep(TutorialStep.Welcome));
            MakeButton(pauseCard.transform, "MAIN MENU", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(130, -118), new Vector2(240, 48), ReturnToMainMenu);
            pausePanel.SetActive(false);
        }

        void RefreshUI()
        {
            CrewRole detected = input.DetectedRole;
            if (detected != CrewRole.None && (!string.Equals(lastSyncedPort, input.Port) || lastSyncedDetectedRole != detected))
            {
                lastSyncedPort = input.Port ?? "";
                lastSyncedDetectedRole = detected;
                PlayerPrefs.SetString("Getaway.Port", lastSyncedPort);
                PlayerPrefs.Save();
                if (welcomePortField != null && !welcomePortField.isFocused) welcomePortField.SetTextWithoutNotify(lastSyncedPort);
                if (pausePortField != null && !pausePortField.isFocused) pausePortField.SetTextWithoutNotify(lastSyncedPort);
            }

            if (welcomeDeviceStatus != null)
            {
                if (!input.CustomController)
                {
                    welcomeDeviceStatus.text = "Mode: Keyboard & Mouse";
                    welcomeDeviceStatus.color = CyanAccent;
                }
                else if (detected != CrewRole.None && input.HasFreshSample)
                {
                    string roleLabel = detected == CrewRole.Driver ? "DRIVER (9600 baud)" : "SHOOTER (115200 baud)";
                    welcomeDeviceStatus.text = $"Detected {roleLabel} on {input.Port}";
                    welcomeDeviceStatus.color = GreenAccent;
                }
                else
                {
                    welcomeDeviceStatus.text = $"Controller: {input.DeviceStatus}";
                    welcomeDeviceStatus.color = input.IsAutoDetecting ? AmberAccent : CyanAccent;
                }
            }
            if (pauseDeviceStatus != null)
            {
                pauseDeviceStatus.text = input.CustomController
                    ? (detected != CrewRole.None && input.HasFreshSample
                        ? $"Detected {detected} on {input.Port} • {input.DeviceStatus}"
                        : $"Status: {input.DeviceStatus}")
                    : "Keyboard & Mouse mode active";
                pauseDeviceStatus.color = input.HasFreshSample ? GreenAccent : CyanAccent;
            }
            if (pauseModeLabel != null)
                pauseModeLabel.text = input.CustomController ? "MODE: CUSTOM" : "MODE: KEYBOARD";
            if (pauseInvertLabel != null)
                pauseInvertLabel.text = input.InvertSteering ? "INVERT: ON" : "INVERT: OFF";

            if (hudRoot == null) return;
            bool showHud = step != TutorialStep.Welcome && step != TutorialStep.Complete;
            hudRoot.SetActive(showHud);

            if (damageOverlay != null)
            {
                float dmg = world != null ? world.DamageFeedback : 0f;
                damageOverlay.color = new Color(0.85f, 0.1f, 0.1f, dmg * 0.38f);
            }

            if (!showHud) return;

            int stepIndex = selectedRole == CrewRole.Driver
                ? (step == TutorialStep.DriverSteer ? 1 : 2)
                : (step == TutorialStep.ShooterAimShoot ? 1 : step == TutorialStep.ShooterBalance ? 2 : 3);
            int totalSteps = selectedRole == CrewRole.Driver ? 2 : 3;
            stepBadgeText.text = $"STEP {stepIndex} / {totalSteps}  •  {(input.ViewingDriver ? "DRIVER SEAT" : "SHOOTER ROOF")}";
            hudStatsText.text = $"HULL {state.Hull}/{GetawayRules.MaxHull}   |   {(int)state.Distance} m";

            balanceBox.SetActive(!input.ViewingDriver);
            if (!input.ViewingDriver)
            {
                ammoText.text = state.ReloadTime > 0f
                    ? $"RELOADING {state.ReloadTime:F1}s"
                    : $"AMMO {state.Ammo} / {state.Reserve}";
                balanceText.text = $"ROOF BALANCE {(int)state.Balance}%";
                balanceFill.fillAmount = Mathf.Clamp01(state.Balance / 100f);
                balanceFill.color = state.Balance >= 60f ? GreenAccent : state.Balance >= 30f ? AmberAccent : RedAccent;
            }

            shieldBanner.SetActive(state.ShieldTime > 0f);
            if (state.ShieldTime > 0f)
            {
                shieldText.text = $"SHIELD ACTIVE: {state.ShieldTime:F1}s";
                shieldFill.fillAmount = Mathf.Clamp01(state.ShieldTime / 8f);
            }

            navBox.SetActive(step == TutorialStep.ShooterPolice);
            if (step == TutorialStep.ShooterPolice)
            {
                var route = GetawayRules.Route;
                int turn; float distToTurn;
                if (route != null) route.NextBend(state.Distance, out turn, out distToTurn);
                else { turn = GetawayRules.Turn(state.Distance); distToTurn = GetawayRules.ToTurn(state.Distance); }
                navText.text = turn == 0
                    ? "STRAIGHT AHEAD"
                    : $"{(turn < 0 ? "<<< TURN LEFT" : "TURN RIGHT >>>")} IN {(int)distToTurn} m";
            }

            bool custom = input.CustomController;
            if (deviceWarningText != null)
            {
                bool warn = custom && !input.HasFreshSample;
                deviceWarningText.gameObject.SetActive(warn);
                if (warn) deviceWarningText.text = $"CONTROLLER NOT DETECTED ({input.DeviceStatus}) — Press [Esc] to connect port or [C] to calibrate";
            }

            switch (step)
            {
                case TutorialStep.DriverSteer:
                    taskTitleText.text = "Driver: Steering & Dodging";
                    checklistText.text =
                        $"{Mark(steeredLeft)} {(custom ? "Turn Steering Wheel Left" : "Steer Left (A / Left Arrow)")}\n" +
                        $"{Mark(steeredRight)} {(custom ? "Turn Steering Wheel Right" : "Steer Right (D / Right Arrow)")}\n" +
                        $"{Mark(dodgedObstacle)} Dodge the incoming barricade";
                    controlsHintText.text = custom
                        ? "Steering Wheel (9600 baud): Turn Left/Right   •   [C] Calibrate   •   [Esc] Controller & Pause"
                        : "[A / D] or [Left / Right] Steer   •   [Mouse] Look around   •   [Esc] Pause";
                    break;

                case TutorialStep.DriverPickups:
                    taskTitleText.text = "Driver: Repair & Shield Packs";
                    checklistText.text =
                        $"{Mark(collectedRepair)} Drive into a green Repair Pack (+1 Hull)\n" +
                        $"{Mark(collectedShield)} Drive into a cyan Shield Pack (Damage Immunity)";
                    controlsHintText.text = custom
                        ? "Turn Steering Wheel into glowing pickups   •   [C] Calibrate   •   [Esc] Pause"
                        : "[A / D] Steer into glowing pickups on the road   •   [Esc] Pause";
                    break;

                case TutorialStep.ShooterAimShoot:
                    taskTitleText.text = "Shooter: Aim, Shoot & Reload";
                    checklistText.text =
                        $"{Mark(targetsDestroyed >= 2)} Destroy road targets ({targetsDestroyed}/2)\n" +
                        $"{Mark(reloadedOnce && state.ReloadTime <= 0f)} {(custom ? "Reload ([R] or empty magazine)" : "Press [R] to reload your magazine")}";
                    controlsHintText.text = custom
                        ? "Gyro (115200 baud): Aim   •   Shoot Button: Fire   •   [C] Calibrate   •   [R] Reload"
                        : "[Mouse] Aim   •   [Left Click / Space] Fire   •   [R] Reload   •   [Esc] Pause";
                    break;

                case TutorialStep.ShooterBalance:
                    taskTitleText.text = "Shooter: Roof Balance";
                    checklistText.text =
                        $"{Mark(balanceHoldSeconds >= 3f)} Stay centered on the roof ({balanceHoldSeconds:F1}s / 3.0s)\n" +
                        (custom ? "Tilt Gyro Left / Right to counter the truck's sway!" : "Counter the truck's sway so you don't fall off!");
                    controlsHintText.text = custom
                        ? "Tilt Gyro Left / Right to Balance on roof   •   [C] Calibrate   •   [Esc] Pause"
                        : "[A / D] or [Left / Right] Lean & Balance on roof   •   [Esc] Pause";
                    break;

                case TutorialStep.ShooterPolice:
                    taskTitleText.text = "Shooter: Rear Police & Navigation";
                    checklistText.text =
                        $"{Mark(policeDefeated)} {(custom ? "Hold Aim Button (180° Rear Zoom) & Shoot the Police Car" : "Hold [Right Click] to look behind & shoot the Police Car")}\n" +
                        "Watch the Navigation Cue at the top — in co-op, call turns for your Driver!";
                    controlsHintText.text = custom
                        ? "Hold Aim Button: 180° Rear Zoom   •   Shoot Button: Fire   •   [C] Calibrate   •   [R] Reload"
                        : "Hold [Right Click] 180° Rear Zoom   •   [Left Click / Space] Shoot   •   [R] Reload";
                    break;
            }

            if (toastText != null)
            {
                bool showToast = !string.IsNullOrEmpty(feedbackToast) && Time.unscaledTime < feedbackUntil;
                toastText.gameObject.SetActive(showToast);
                if (showToast) toastText.text = feedbackToast;
            }
        }

        static string Mark(bool done) => done ? "<color=#22C55E>[✓]</color>" : "<color=#F59E0B>[ ]</color>";

        void ShowOverlay(string title, string subtitle, string body, string primaryLabel, UnityEngine.Events.UnityAction primaryAction, string secondaryLabel, UnityEngine.Events.UnityAction secondaryAction, string thirdLabel, UnityEngine.Events.UnityAction thirdAction, bool showHardwareRow)
        {
            overlayCard.SetActive(true);
            if (welcomeHardwareRow != null) welcomeHardwareRow.SetActive(showHardwareRow);
            overlayTitle.text = title;
            overlaySubtitle.text = subtitle;
            overlayBody.text = body;

            bool hasThird = !string.IsNullOrEmpty(thirdLabel);
            Place((RectTransform)overlayPrimaryBtn.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(hasThird ? -250 : -150, 38), new Vector2(hasThird ? 230 : 260, 56));
            Place((RectTransform)overlaySecondaryBtn.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(hasThird ? 0 : 150, 38), new Vector2(hasThird ? 230 : 260, 56));

            overlayPrimaryLabel.text = primaryLabel;
            overlayPrimaryBtn.onClick.RemoveAllListeners();
            if (primaryAction != null) overlayPrimaryBtn.onClick.AddListener(primaryAction);
            overlaySecondaryLabel.text = secondaryLabel;
            overlaySecondaryBtn.onClick.RemoveAllListeners();
            if (secondaryAction != null) overlaySecondaryBtn.onClick.AddListener(secondaryAction);

            if (overlayThirdBtn != null)
            {
                overlayThirdBtn.gameObject.SetActive(hasThird);
                if (hasThird)
                {
                    overlayThirdLabel.text = thirdLabel;
                    overlayThirdBtn.onClick.RemoveAllListeners();
                    if (thirdAction != null) overlayThirdBtn.onClick.AddListener(thirdAction);
                }
            }
        }

        void HideOverlay() => overlayCard.SetActive(false);

        GameObject Card(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, Color borderColor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Place((RectTransform)go.transform, anchorMin, anchorMax, pivot, pos, size);
            go.GetComponent<Image>().color = BgDark;

            var border = new GameObject("Border", typeof(RectTransform), typeof(GetawayButtonGraphic));
            border.transform.SetParent(go.transform, false);
            Stretch((RectTransform)border.transform);
            var graphic = border.GetComponent<GetawayButtonGraphic>();
            graphic.Top = graphic.Bottom = Color.clear;
            graphic.Outline = borderColor;
            graphic.raycastTarget = false;
            return go;
        }

        TMP_Text MakeText(Transform parent, string content, float size, FontStyles style, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = content;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        Button MakeButton(Transform parent, string label, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            Button btn;
            if (ButtonPrefab != null)
            {
                btn = Instantiate(ButtonPrefab, parent);
                btn.name = label;
            }
            else
            {
                var go = new GameObject(label, typeof(RectTransform), typeof(GetawayButtonGraphic), typeof(Button));
                go.transform.SetParent(parent, false);
                btn = go.GetComponent<Button>();
                var txt = MakeText(go.transform, label, 20, FontStyles.Bold, TextPrimary, TextAlignmentOptions.Center);
                Stretch(txt.rectTransform);
            }

            Place((RectTransform)btn.transform, anchorMin, anchorMax, pivot, pos, size);
            var tmp = btn.GetComponentInChildren<TMP_Text>();
            if (tmp != null)
            {
                if (font != null) tmp.font = font;
                tmp.text = label;
            }
            btn.onClick.RemoveAllListeners();
            if (onClick != null) btn.onClick.AddListener(onClick);
            return btn;
        }

        TMP_InputField MakeInputField(Transform parent, string placeholder, string initialValue, Vector2 pos, Vector2 size)
        {
            var go = new GameObject("PortField", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            go.transform.SetParent(parent, false);
            Place((RectTransform)go.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            go.GetComponent<Image>().color = new Color32(30, 41, 59, 255);

            var area = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            area.transform.SetParent(go.transform, false);
            Stretch((RectTransform)area.transform);
            ((RectTransform)area.transform).offsetMin = new Vector2(12, 4);
            ((RectTransform)area.transform).offsetMax = new Vector2(-12, -4);

            var phText = MakeText(area.transform, placeholder, 18, FontStyles.Italic, TextMuted, TextAlignmentOptions.Left);
            Stretch(phText.rectTransform);
            var text = MakeText(area.transform, "", 19, FontStyles.Bold, TextPrimary, TextAlignmentOptions.Left);
            Stretch(text.rectTransform);

            var field = go.GetComponent<TMP_InputField>();
            field.textViewport = (RectTransform)area.transform;
            field.textComponent = text;
            field.placeholder = phText;
            field.SetTextWithoutNotify(initialValue ?? "");
            return field;
        }

        static void Place(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
        #endregion
    }
}
