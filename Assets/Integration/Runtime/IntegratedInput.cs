using System;
using System.Globalization;
using System.IO.Ports;
using System.Threading;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Getaway.Integration
{
    /// <summary>One local device feeds the same validated network input path as keyboard testing.</summary>
    public class IntegratedInput : MonoBehaviour
    {
        public static IntegratedInput Instance { get; private set; }
        public float SteeringSensitivity = 1;
        public bool CustomController;
        [SerializeField] SoloDebugTuning soloDebugTuning;
        public SoloDebugTuning Tuning => soloDebugTuning;
        public bool ExternalSession { get; set; }
        public bool ExternalDriverView { get; set; } = true;
        public bool ExternalPlaying { get; set; }
        public bool ExternalMenuOpen { get; set; }
        public float ExternalSteering { get; private set; }
        public float ExternalWalking { get; private set; }
        public bool ExternalFire { get; private set; }
        public bool ExternalReloadPressed { get; private set; }
        public void ResetExternalAim(float yaw = 0f, float pitch = 4f)
        {
            AimYaw = yaw;
            AimPitch = pitch;
            aimTurnOffset = 0f;
            DriverLookYaw = 0f;
            DriverLookPitch = 0f;
        }
        public bool DebugDriverCamera { get; private set; } = true;
        public bool ViewingDriver => ExternalSession
            ? ExternalDriverView
            : IntegratedCrew.Session != null && IntegratedCrew.Session.SoloDebug.Value
                ? DebugDriverCamera : IntegratedCrew.Local != null && IntegratedCrew.Local.Role.Value == CrewRole.Driver;
        public float DriverLookYaw { get; private set; }
        public float DriverLookPitch { get; private set; }
        public float MouseSensitivity = .12f;
        public string Port = "";
        public float SteeringFullScale = 1.57f;
        public bool InvertSteering;
        [Header("Gyro smoothing")]
        [Tooltip("Base low-pass cutoff (Hz) when holding the gyro steady. Lower values reduce jitter more.")]
        [Min(.1f)] public float GyroMinCutoff = 1.5f;
        [Tooltip("Responsiveness boost proportional to angular speed (Hz per deg/s). Higher values reduce lag during fast turns.")]
        [Min(0f)] public float GyroBeta = 0.08f;
        [Tooltip("Low-pass cutoff (Hz) for angular speed estimation.")]
        [Min(.1f)] public float GyroDerivativeCutoff = 1.0f;
        [Tooltip("Angular hysteresis deadband in degrees to suppress micro-jitter and 2-decimal serial quantization.")]
        [Min(0f)] public float GyroDeadbandDegrees = 0.45f;
        public string DeviceStatus { get { lock (gate) return deviceStatus; } }
        public CrewRole DetectedRole { get { lock (gate) return detectedRole; } }
        public bool IsAutoDetecting { get { lock (gate) return autoDetecting; } }
        public bool Aiming { get; private set; }
        public float AimYaw { get; private set; }
        float aimTurnOffset;
        public float AimCameraYaw => GetawayRules.NormalizeYaw(AimYaw + aimTurnOffset);
        float ShooterHorizontalDirection => Mathf.Cos(AimCameraYaw * Mathf.Deg2Rad) < 0 ? -1f : 1f;
        public float AimPitch { get; private set; } = 4;
        readonly object gate = new();
        Thread reader;
        volatile bool stop;
        string deviceStatus = "Not connected";
        Vector3 sample, neutral;
        bool aimButton, shootButton;
        long sampleTime;
        int sampleSequence;
        bool resetGyroFilters = true;
        GyroAxisFilter rollFilter, pitchFilter, yawFilter;
        int lastAppliedSequence;
        long lastAppliedSampleTime;
        float nextSend;
        bool calibrateNext;
        bool reconnectDeviceForSoloRole;
        CrewRole detectedRole = CrewRole.None;
        bool autoDetecting;
        void Awake() { Instance = this; }
        public bool HasFreshSample
        {
            get { lock (gate) return sampleTime != 0 && Age(sampleTime) < .5; }
        }
        static double Age(long timestamp) => (System.Diagnostics.Stopwatch.GetTimestamp() - timestamp) / (double)System.Diagnostics.Stopwatch.Frequency;
        public void ConnectDevice()
        {
            DisconnectDevice();
            if (reader != null) return;
            bool shooter;
            if (ExternalSession)
            {
                shooter = !ExternalDriverView;
            }
            else
            {
                var crew = IntegratedCrew.Local;
                if (crew == null || crew.Role.Value == CrewRole.None) { SetStatus("Choose your role before connecting hardware."); return; }
                shooter = crew.Role.Value == CrewRole.Shooter;
                var session = IntegratedCrew.Session;
                if (session != null && session.SoloDebug.Value) shooter = !DebugDriverCamera;
            }
            if (string.IsNullOrWhiteSpace(Port)) { SetStatus("Enter a serial port, e.g. COM3 or /dev/ttyACM0."); return; }
            string port = Port.Trim();
            stop = false; calibrateNext = true;
            reader = new Thread(() => ReadDevice(port, shooter)) { IsBackground = true, Name = "Getaway custom controller" };
            reader.Start();
        }
        public void AutoDetectDevice(CrewRole? expectedRole = null)
        {
            DisconnectDevice();
            if (reader != null) return;
            string[] rawPorts = SerialPort.GetPortNames();
            if (rawPorts == null || rawPorts.Length == 0)
            {
                SetStatus("No serial ports found on this device.");
                return;
            }
            var ports = new System.Collections.Generic.List<string>(rawPorts.Length);
            if (!string.IsNullOrWhiteSpace(Port))
            {
                string preferred = Port.Trim();
                foreach (var p in rawPorts)
                    if (string.Equals(p, preferred, StringComparison.OrdinalIgnoreCase)) ports.Add(p);
            }
            foreach (var p in rawPorts)
                if (!ports.Contains(p)) ports.Add(p);

            stop = false; calibrateNext = true;
            lock (gate) { autoDetecting = true; detectedRole = CrewRole.None; deviceStatus = "Scanning serial ports…"; }
            reader = new Thread(() => AutoDetectWorker(ports, expectedRole)) { IsBackground = true, Name = "Getaway controller auto-detect" };
            reader.Start();
        }
        void AutoDetectWorker(System.Collections.Generic.List<string> ports, CrewRole? expectedRole)
        {
            string foundPort = null;
            bool foundShooter = false;
            try
            {
                foreach (string port in ports)
                {
                    if (stop) return;
                    SetStatus($"Scanning {port}…");
                    if ((expectedRole == null || expectedRole == CrewRole.Shooter) && ProbePort(port, 115200, true))
                    {
                        foundPort = port; foundShooter = true; break;
                    }
                    if (stop) return;
                    if ((expectedRole == null || expectedRole == CrewRole.Driver) && ProbePort(port, 9600, false))
                    {
                        foundPort = port; foundShooter = false; break;
                    }
                }
            }
            finally
            {
                lock (gate) { autoDetecting = false; }
            }
            if (stop) return;
            if (foundPort == null)
            {
                SetStatus(expectedRole.HasValue
                    ? $"No {expectedRole.Value} controller found. Check USB or port."
                    : "No controller detected. Check USB or enter port manually.");
                return;
            }
            Port = foundPort;
            lock (gate) { detectedRole = foundShooter ? CrewRole.Shooter : CrewRole.Driver; }
            ReadDevice(foundPort, foundShooter);
        }
        bool ProbePort(string port, int baud, bool shooter)
        {
            try
            {
                using var serial = new SerialPort(port, baud) { ReadTimeout = 120, WriteTimeout = 100 };
                serial.Open();
                serial.DiscardInBuffer();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                bool skippedFirst = false;
                while (!stop && sw.ElapsedMilliseconds < 650)
                {
                    string line;
                    try { line = serial.ReadLine(); } catch (TimeoutException) { continue; }
                    if (!skippedFirst) { skippedFirst = true; continue; }
                    if (line.Length <= 160 && TryParseSample(line, shooter, out _, out _, out _))
                        return true;
                }
            }
            catch (Exception) { }
            return false;
        }
        public void DisconnectDevice()
        {
            stop = true;
            if (reader != null && !reader.Join(300))
            {
                // Keep its cancellation flag set until the worker exits; never start a second reader.
                SetStatus("Serial device is still closing. Try again shortly.");
                return;
            }
            reader = null;
            lock (gate) { sampleTime = 0; sampleSequence = 0; resetGyroFilters = true; autoDetecting = false; detectedRole = CrewRole.None; deviceStatus = "Not connected"; }
        }
        void SetStatus(string value) { lock (gate) deviceStatus = value; }
        void ReadDevice(string port, bool shooter)
        {
            try
            {
                using var serial = new SerialPort(port, shooter ? 115200 : 9600) { ReadTimeout = 100, WriteTimeout = 100 };
                serial.Open();
                serial.DiscardInBuffer();
                SetStatus("Connected • waiting for controller data");
                while (!stop)
                {
                    string line;
                    try { line = serial.ReadLine(); } catch (TimeoutException) { continue; }
                    if (line.Length > 160) continue;
                    if (!TryParseSample(line, shooter, out Vector3 value, out bool aim, out bool shoot)) continue;
                    long now = System.Diagnostics.Stopwatch.GetTimestamp();
                    lock (gate)
                    {
                        sample = value; aimButton = aim; shootButton = shoot;
                        sampleTime = now;
                        sampleSequence++;
                        if (calibrateNext) { neutral = sample; calibrateNext = false; resetGyroFilters = true; }
                        deviceStatus = shooter ? "Gyro connected • 115200 baud" : "Steering connected • 9600 baud";
                    }
                }
            }
            catch (Exception error) { SetStatus("Controller unavailable: " + error.Message); }
            finally { lock (gate) { sampleTime = 0; resetGyroFilters = true; } }
        }
        public static bool TryParseSample(string line, bool shooter, out Vector3 value, out bool aim, out bool shoot)
        {
            value = Vector3.zero; aim = shoot = false;
            string[] fields = line.Trim().Split(',');
            if (fields.Length != (shooter ? 5 : 1)) return false;
            if (!float.TryParse(fields[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) || !GetawayRules.Finite(x)) return false;
            value.x = x;
            if (!shooter) return true;
            if (!float.TryParse(fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y) || !GetawayRules.Finite(y) ||
                !float.TryParse(fields[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) || !GetawayRules.Finite(z) ||
                !int.TryParse(fields[3], out int a) || (a != 0 && a != 1) ||
                !int.TryParse(fields[4], out int s) || (s != 0 && s != 1)) return false;
            value = new Vector3(x, y, z); aim = a == 1; shoot = s == 1; return true;
        }
        public void Calibrate()
        {
            lock (gate)
            {
                if (sampleTime != 0) { neutral = sample; resetGyroFilters = true; }
                else calibrateNext = true;
            }
        }
        public void ChangeMode(bool custom) { DisconnectDevice(); CustomController = custom; Aiming = false; }
        void Update()
        {
            ExternalReloadPressed = false;
            var crew = IntegratedCrew.Local; var session = IntegratedCrew.Session;
            if (!ExternalSession && (crew == null || session == null)) { ReleaseCursor(); return; }
            var keys = Keyboard.current;
            if (!ExternalSession && session.SoloDebug.Value && Application.isFocused && keys != null && keys.tabKey.wasPressedThisFrame)
            {
                DebugDriverCamera = !DebugDriverCamera;
                crew.SendInput(0, 0, AimYaw, AimPitch, false);
                nextSend = 0; Aiming = false;
                if (CustomController && !string.IsNullOrWhiteSpace(Port))
                {
                    DisconnectDevice();
                    reconnectDeviceForSoloRole = true;
                }
            }
            if (reconnectDeviceForSoloRole)
            {
                DisconnectDevice();
                if (reader == null) { reconnectDeviceForSoloRole = false; ConnectDevice(); }
            }
            bool playing = ExternalSession ? ExternalPlaying : session.State.Value.Phase == RoundPhase.Playing;
            bool menuOpen = ExternalSession ? ExternalMenuOpen : IntegratedGetaway.MenuOpen;
            bool active = playing && Application.isFocused && !menuOpen;
            Cursor.lockState = active ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !active;
            if (keys != null && keys.cKey.wasPressedThisFrame && Application.isFocused) Calibrate();
            if (!playing) { ExternalSteering = 0; ExternalWalking = 0; ExternalFire = false; return; }
            if (Application.isFocused && !menuOpen && keys != null && !ViewingDriver && keys.rKey.wasPressedThisFrame)
            {
                if (ExternalSession) ExternalReloadPressed = true;
                else crew.Reload();
            }
            float horizontal = 0; bool fire = false;
            Aiming = false;
            if (Application.isFocused && !menuOpen)
            {
                if (CustomController)
                {
                    bool fresh;
                    Vector3 currentSample, currentNeutral;
                    bool currentAim, currentShoot, doReset;
                    long currentSampleTime;
                    int currentSequence;
                    lock (gate)
                    {
                        currentSampleTime = sampleTime;
                        fresh = currentSampleTime != 0 && Age(currentSampleTime) < .5;
                        currentSample = sample;
                        currentNeutral = neutral;
                        currentAim = aimButton;
                        currentShoot = shootButton;
                        currentSequence = sampleSequence;
                        doReset = resetGyroFilters;
                        resetGyroFilters = false;
                    }
                    if (!fresh || doReset || ViewingDriver)
                    {
                        rollFilter.Reset();
                        pitchFilter.Reset();
                        yawFilter.Reset();
                        lastAppliedSampleTime = 0;
                        lastAppliedSequence = 0;
                    }
                    if (fresh)
                    {
                        Vector3 centered = currentSample - currentNeutral;
                        if (ViewingDriver)
                        {
                            horizontal = GetawayRules.Axis(centered.x / Mathf.Max(.01f, SteeringFullScale) * (InvertSteering ? -1 : 1), .05f);
                        }
                        else
                        {
                            bool newPacket = currentSequence != lastAppliedSequence;
                            float frameDt = Time.unscaledDeltaTime;
                            float packetDt = lastAppliedSampleTime != 0
                                ? (float)((currentSampleTime - lastAppliedSampleTime) / (double)System.Diagnostics.Stopwatch.Frequency)
                                : frameDt;
                            if (newPacket)
                            {
                                lastAppliedSequence = currentSequence;
                                lastAppliedSampleTime = currentSampleTime;
                            }
                            float sinceLastPacket = (float)Age(currentSampleTime);

                            float rawRollDeg = centered.x * Mathf.Rad2Deg;
                            float rawPitchDeg = Mathf.Clamp(-centered.y * Mathf.Rad2Deg + 4f, -25f, 60f);
                            float rawYawDeg = GetawayRules.NormalizeYaw(Mathf.DeltaAngle(currentNeutral.z * Mathf.Rad2Deg, currentSample.z * Mathf.Rad2Deg));

                            float smoothRollDeg = rollFilter.Step(rawRollDeg, newPacket, packetDt, frameDt, sinceLastPacket,
                                GyroMinCutoff, GyroBeta, GyroDerivativeCutoff, GyroDeadbandDegrees, false);
                            float smoothPitchDeg = pitchFilter.Step(rawPitchDeg, newPacket, packetDt, frameDt, sinceLastPacket,
                                GyroMinCutoff, GyroBeta, GyroDerivativeCutoff, GyroDeadbandDegrees, false);
                            float smoothYawDeg = yawFilter.Step(rawYawDeg, newPacket, packetDt, frameDt, sinceLastPacket,
                                GyroMinCutoff, GyroBeta, GyroDerivativeCutoff, GyroDeadbandDegrees, true);

                            horizontal = GetawayRules.Axis(-(smoothRollDeg * Mathf.Deg2Rad) / .45f, .1f);
                            AimYaw = smoothYawDeg;
                            AimPitch = Mathf.Clamp(smoothPitchDeg, -25f, 60f);
                            Aiming = currentAim;
                            fire = currentShoot;
                        }
                    }
                }
                else
                {
                    if (keys != null) horizontal = (keys.dKey.isPressed || keys.rightArrowKey.isPressed ? 1 : 0) - (keys.aKey.isPressed || keys.leftArrowKey.isPressed ? 1 : 0);
                    var mouse = Mouse.current;
                    Aiming = !ViewingDriver && mouse != null && mouse.rightButton.isPressed;
                    fire = !ViewingDriver && ((mouse != null && mouse.leftButton.isPressed) || (keys != null && keys.spaceKey.isPressed));
                    if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
                    {
                        float aimScale = soloDebugTuning != null ? soloDebugTuning.MouseAimSensitivityMultiplier : 1f;
                        Vector2 delta = mouse.delta.ReadValue() * MouseSensitivity * aimScale * (Aiming ? .55f : 1);
                        if (ViewingDriver)
                        {
                            DriverLookYaw = Mathf.Clamp(DriverLookYaw + delta.x, -85, 85);
                            DriverLookPitch = Mathf.Clamp(DriverLookPitch - delta.y, -55, 55);
                        }
                        else
                        {
                            AimYaw = GetawayRules.NormalizeYaw(AimYaw + delta.x);
                            AimPitch = Mathf.Clamp(AimPitch - delta.y, -25, 60);
                        }
                    }
                }
            }
            aimTurnOffset = Mathf.MoveTowardsAngle(aimTurnOffset,
                Aiming && !ViewingDriver ? 180f : 0f, 720f * Time.unscaledDeltaTime);
            if (ExternalSession)
            {
                float driverInputScale = soloDebugTuning != null ? soloDebugTuning.DriverInputSensitivityMultiplier : 1f;
                float shooterInputScale = soloDebugTuning != null ? soloDebugTuning.ShooterBalanceInputMultiplier : 1f;
                ExternalSteering = ViewingDriver ? Mathf.Clamp(horizontal * SteeringSensitivity * driverInputScale, -1, 1) : 0f;
                ExternalWalking = ViewingDriver ? 0f : horizontal * shooterInputScale * ShooterHorizontalDirection;
                ExternalFire = !ViewingDriver && fire;
                return;
            }
            if (Time.unscaledTime < nextSend) return;
            nextSend = Time.unscaledTime + .04f;
            bool driver = crew.Role.Value == CrewRole.Driver;
            if (session.SoloDebug.Value)
            {
                // Solo Debug assigns the player one seat. The unoccupied seat gets a lightweight local autopilot.
                var state = session.State.Value;
                float steering = 0, walking = 0, outputYaw = AimCameraYaw, outputPitch = AimPitch;
                bool outputFire = false;
                if (ViewingDriver)
                {
                    float driverInputScale = soloDebugTuning != null ? soloDebugTuning.DriverInputSensitivityMultiplier : 1f;
                    steering = Mathf.Clamp(horizontal * SteeringSensitivity * driverInputScale, -1, 1);
                    bool shooterEnabled = soloDebugTuning == null || soloDebugTuning.ShooterAutopilotEnabled;
                    if (shooterEnabled)
                    {
                        (outputYaw, outputPitch, outputFire) = AutomatedShooterInput(session, state, soloDebugTuning);
                        walking = AutomatedShooterBalance(state, soloDebugTuning) *
                            (soloDebugTuning != null ? soloDebugTuning.ShooterBalanceInputMultiplier : 1f);
                    }
                    Aiming = outputFire;
                }
                else
                {
                    if (soloDebugTuning == null || soloDebugTuning.DriverAutopilotEnabled)
                        steering = AutomatedDriverSteering(state, soloDebugTuning);
                    float shooterInputScale = soloDebugTuning != null ? soloDebugTuning.ShooterBalanceInputMultiplier : 1f;
                    walking = horizontal * shooterInputScale * ShooterHorizontalDirection;
                    outputFire = fire;
                }
                crew.SendInput(steering, walking, outputYaw, outputPitch, outputFire);
            }
            else
            {
                float driverInputScale = soloDebugTuning != null ? soloDebugTuning.DriverInputSensitivityMultiplier : 1f;
                float shooterInputScale = soloDebugTuning != null ? soloDebugTuning.ShooterBalanceInputMultiplier : 1f;
                crew.SendInput(driver ? Mathf.Clamp(horizontal * SteeringSensitivity * driverInputScale, -1, 1) : 0,
                    driver ? 0 : horizontal * shooterInputScale * ShooterHorizontalDirection,
                    AimCameraYaw, AimPitch, fire);
            }
        }

        public static float ComputeAutoDriverSteering(RoundState state, SoloDebugTuning tuning) => AutomatedDriverSteering(state, tuning);
        public static float ComputeAutoShooterBalance(RoundState state, SoloDebugTuning tuning) => AutomatedShooterBalance(state, tuning);

        static float AutomatedDriverSteering(RoundState state, SoloDebugTuning tuning)
        {
            float curveCompensation = tuning != null ? tuning.DriverCurveCompensation : 1f;
            float centeringGain = tuning != null ? tuning.DriverCenteringGain : 1.2f;
            float authority = tuning != null ? Mathf.Max(.01f, tuning.DriverLateralAuthority) : 8f;
            float maximum = tuning != null ? tuning.DriverMaximumSteering : 1f;
            float curveDrift = 0;
            var route = GetawayRules.Route;
            if (route != null) curveDrift = RouteGeometry.CurveDrift(route, state.Distance, state.Speed);
            return Mathf.Clamp((curveDrift * curveCompensation - state.TruckX * centeringGain) / authority, -maximum, maximum);
        }

        static float AutomatedShooterBalance(RoundState state, SoloDebugTuning tuning)
        {
            float positionGain = tuning != null ? tuning.ShooterBalancePositionGain : 1.2f;
            float velocityGain = tuning != null ? tuning.ShooterBalanceVelocityGain : 1f;
            float authority = tuning != null ? Mathf.Max(.01f, tuning.ShooterBalanceAuthority) : 2.2f;
            return Mathf.Clamp((-state.RoofVelocity * velocityGain - state.RoofX * positionGain) / authority, -1, 1);
        }

        static (float yaw, float pitch, bool fire) AutomatedShooterInput(IntegratedCrew session, RoundState state, SoloDebugTuning tuning)
        {
            bool autoReload = tuning == null || tuning.ShooterAutoReload;
            bool autoFire = tuning == null || tuning.ShooterAutoFire;
            if (autoReload && state.Ammo == 0 && state.Reserve > 0 && state.ReloadTime <= 0) session.Reload();
            float minRange = tuning != null ? tuning.ShooterMinimumTargetRange : 1f;
            float maxRange = tuning != null ? tuning.ShooterMaximumTargetRange : 190f;
            float maxLateral = tuning != null ? tuning.ShooterMaximumLateralOffset : 35f;
            float policePriority = tuning != null ? tuning.PursuingPolicePriority : .65f;
            float aimHeight = tuning != null ? tuning.TargetAimHeightFraction : .45f;
            float bestScore = float.PositiveInfinity, bestYaw = 0, bestPitch = 4;
            bool found = false;
            var route = GetawayRules.Route;
            RoutePoint origin = default;
            if (route != null) origin = route.Sample(state.Distance);
            Vector3 muzzle = GetawayRules.Muzzle(state.TruckX, state.RoofX);
            for (int i = 0; i < session.Threats.Count; i++)
            {
                var threat = session.Threats[i];
                if (!threat.Active || GetawayRules.IsPickup(threat.Kind)) continue;
                Vector3 delta;
                if (route != null)
                {
                    RoutePoint target = route.Sample(threat.RouteDistance);
                    Vector3 relative = Quaternion.Inverse(origin.Rotation) * target.RelativeTo(origin, threat.LaneOffset);
                    delta = new Vector3(relative.x - muzzle.x, GetawayRules.ThreatSize(threat.Kind).y * aimHeight - muzzle.y, relative.z - muzzle.z);
                }
                else
                {
                    Vector3 target = new Vector3(threat.X, GetawayRules.ThreatSize(threat.Kind).y * aimHeight, threat.Z);
                    delta = target - muzzle;
                }
                float horizontal = new Vector2(delta.x, delta.z).magnitude;
                float range = new Vector3(delta.x, delta.y, delta.z).magnitude;
                if (range < minRange || range > maxRange || Mathf.Abs(delta.x) > maxLateral) continue;
                float priority = range;
                if (threat.Kind == ThreatKind.Police && threat.Phase == ThreatPhase.Pursuing) priority *= policePriority;
                if (priority >= bestScore) continue;
                bestScore = priority;
                bestYaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
                bestPitch = Mathf.Atan2(delta.y, Mathf.Max(.01f, horizontal)) * Mathf.Rad2Deg;
                found = true;
            }
            if (found && autoFire && state.Ammo > 0 && state.ReloadTime <= 0) return (bestYaw, bestPitch, true);
            return (found ? bestYaw : 0, found ? bestPitch : 4, false);
        }
        public void ReleaseCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        void OnDisable()
        {
            DisconnectDevice(); ReleaseCursor();
            if (Instance == this) Instance = null;
        }
    }

    /// <summary>Adaptive One-Euro filter with hysteresis deadband for jitter-free serial gyro angles.</summary>
    public struct GyroAxisFilter
    {
        bool initialized;
        float anchor;
        float filteredRate;
        public float Value { get; private set; }

        public void Reset()
        {
            initialized = false;
            anchor = 0f;
            filteredRate = 0f;
            Value = 0f;
        }

        public float Step(float raw, bool newPacket, float packetDt, float frameDt, float sinceLastPacket,
            float minCutoff, float beta, float derivativeCutoff, float deadband, bool wrapping)
        {
            if (!GetawayRules.Finite(raw)) return Value;
            float normalizedRaw = wrapping ? GetawayRules.NormalizeYaw(raw) : raw;
            if (!initialized)
            {
                initialized = true;
                anchor = normalizedRaw;
                filteredRate = 0f;
                Value = normalizedRaw;
                return Value;
            }

            float safeFrameDt = Mathf.Clamp(frameDt, 0.0001f, 0.1f);
            float safeDerivativeCutoff = Mathf.Max(0.1f, derivativeCutoff);
            float safeDeadband = Mathf.Max(0f, deadband);

            if (newPacket)
            {
                float previousAnchor = anchor;
                float delta = wrapping ? Mathf.DeltaAngle(anchor, normalizedRaw) : normalizedRaw - anchor;
                if (Mathf.Abs(delta) > safeDeadband)
                {
                    float shifted = normalizedRaw - Mathf.Sign(delta) * safeDeadband;
                    anchor = wrapping ? GetawayRules.NormalizeYaw(shifted) : shifted;
                }

                float safePacketDt = Mathf.Clamp(packetDt, 0.002f, 0.25f);
                float step = wrapping ? Mathf.DeltaAngle(previousAnchor, anchor) : anchor - previousAnchor;
                float instantRate = step / safePacketDt;
                float rateAlpha = SmoothingAlpha(safePacketDt, safeDerivativeCutoff);
                filteredRate = Mathf.Lerp(filteredRate, instantRate, rateAlpha);
            }
            else if (sinceLastPacket > 0.08f)
            {
                float rateAlpha = SmoothingAlpha(safeFrameDt, safeDerivativeCutoff);
                filteredRate = Mathf.Lerp(filteredRate, 0f, rateAlpha);
            }

            float cutoff = Mathf.Max(0.1f, minCutoff) + Mathf.Max(0f, beta) * Mathf.Abs(filteredRate);
            float alpha = SmoothingAlpha(safeFrameDt, cutoff);
            if (wrapping)
            {
                float error = Mathf.DeltaAngle(Value, anchor);
                Value = GetawayRules.NormalizeYaw(Value + error * alpha);
            }
            else
            {
                Value = Mathf.Lerp(Value, anchor, alpha);
            }
            return Value;
        }

        static float SmoothingAlpha(float dt, float cutoffHz)
        {
            if (dt <= 0f || cutoffHz <= 0f) return 1f;
            float tau = 1f / (2f * Mathf.PI * cutoffHz);
            return 1f - Mathf.Exp(-dt / tau);
        }
    }
}
