using System;
using Getaway.Integration;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.Netcode;
using UnityEngine.SceneManagement;

public static class IntegrationBuild
{
    const string Scene = "Assets/Scenes/IntegratedGetaway.unity";
    public static void Verify()
    {
        Require(IntegratedInput.TryParseSample("0.25,-0.1,0.3,1,0", true, out var angles, out bool aim, out bool shoot) && aim && !shoot && Mathf.Abs(angles.x - .25f) < .001f, "Gyro packet parsing");
        Require(IntegratedInput.TryParseSample("-0.0123,0.1456,-1.5708,1,0", true, out var preciseAngles, out bool pAim, out bool pShoot) && pAim && !pShoot && Mathf.Abs(preciseAngles.x + .0123f) < .0001f && Mathf.Abs(preciseAngles.z + 1.5708f) < .0001f, "High-precision gyro packet parsing");
        Require(IntegratedInput.TryParseSample("1.57", false, out _, out _, out _), "Steering packet parsing");
        foreach (var bad in new[] { "NaN", "Infinity", "nan,0,0,1,0", "0,0,0,2,0", "0,0,0,1", "boot message" })
            Require(!IntegratedInput.TryParseSample(bad, bad.Contains(","), out _, out _, out _), "Reject invalid packet: " + bad);
        VerifyGyroFilter();
        var threat = new RoadThreat { X = 0, Z = -12, Kind = ThreatKind.Traffic, Active = true };
        Require(GetawayRules.CrossesTruck(threat, 12, 0), "Swept collision prevents tunneling");
        Require(!GetawayRules.CrossesTruck(threat, 12, 8), "Clear adjacent lane");
        Require(!GetawayRules.CrossesTruck(threat, -11, 0), "Passed traffic does not collide again");
        threat.Z = 40;
        Require(GetawayRules.ThreatBounds(threat).IntersectRay(new Ray(new Vector3(0, 1, 0), Vector3.forward)), "Shot intersects target geometry");
        Require(!GetawayRules.ThreatBounds(threat).IntersectRay(new Ray(new Vector3(6, 1, 0), Vector3.forward)), "Shot misses adjacent lane");
        Require(GetawayRules.Axis(float.NaN, .1f) == 0 && GetawayRules.Axis(.05f, .1f) == 0 && GetawayRules.Axis(2, .1f) == 1, "Safe input deadzone and clamping");
        Debug.Log(DowntownVerification.Geometry());
        var opened = SceneManager.GetSceneByPath(Scene);
        bool alreadyOpen = opened.IsValid() && opened.isLoaded;
        if (!alreadyOpen) opened = EditorSceneManager.OpenScene(Scene, OpenSceneMode.Additive);
        try
        {
            IntegratedGetaway game = null; NetworkManager manager = null;
            foreach (var root in opened.GetRootGameObjects())
            { game = game != null ? game : root.GetComponentInChildren<IntegratedGetaway>(); manager = manager != null ? manager : root.GetComponentInChildren<NetworkManager>(); }
            Require(game != null && manager != null, "Scene has integration and networking");
            Require(manager.NetworkConfig.PlayerPrefab.GetComponent<IntegratedCrew>() != null, "Scene uses integrated crew prefab");
            Require(game.GetComponent<IntegratedWorld>().TruckArtwork != null && game.GetComponent<IntegratedWorld>().ShooterArtwork != null, "Branch artwork references resolve");
            Require(game.GetComponent<NetworkStartUI>() == null, "Legacy lobby is excluded");
        }
        finally { if (!alreadyOpen) EditorSceneManager.CloseScene(opened, true); }
        Debug.Log("GETAWAY_RULES_PASS: packet validation, collision, aiming, scene and prefab references");
    }
    public static void VerifyAndBuild()
    {
        Verify();
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { Scene }, locationPathName = "/tmp/getaway-integration-build/Getaway.x86_64",
            target = BuildTarget.StandaloneLinux64, options = BuildOptions.Development
        });
        if (report.summary.result != BuildResult.Succeeded) throw new Exception("Integration build failed: " + report.summary.result);
        Debug.Log("GETAWAY_BUILD_PASS");
    }
    static void VerifyGyroFilter()
    {
        const float frameDt = 1f / 60f, packetDt = 0.05f;
        const float minCutoff = 1.5f, beta = 0.08f, dCutoff = 1.0f, deadband = 0.45f;

        // 1. Static 2-decimal radian quantization (0 <-> 0.573 deg at 20 Hz) settles cleanly.
        var quantFilter = new GyroAxisFilter();
        float qMin = float.PositiveInfinity, qMax = float.NegativeInfinity;
        for (int f = 0; f < 60; f++)
        {
            bool newPacket = f % 3 == 0;
            float raw = (f / 3) % 2 == 0 ? 0f : 0.573f;
            float v = quantFilter.Step(raw, newPacket, packetDt, frameDt, (f % 3) * frameDt, minCutoff, beta, dCutoff, deadband, false);
            if (f >= 30) { qMin = Mathf.Min(qMin, v); qMax = Mathf.Max(qMax, v); }
        }
        Require(qMax - qMin < 0.01f, "Gyro filter suppresses 2-decimal quantization jitter");

        // 2. Larger +/-1.2 deg 20 Hz alternating noise is strongly attenuated.
        var noiseFilter = new GyroAxisFilter();
        float nMin = float.PositiveInfinity, nMax = float.NegativeInfinity;
        for (int f = 0; f < 60; f++)
        {
            bool newPacket = f % 3 == 0;
            float raw = (f / 3) % 2 == 0 ? 1.2f : -1.2f;
            float v = noiseFilter.Step(raw, newPacket, packetDt, frameDt, (f % 3) * frameDt, minCutoff, beta, dCutoff, deadband, false);
            if (f >= 30) { nMin = Mathf.Min(nMin, v); nMax = Mathf.Max(nMax, v); }
        }
        Require(nMax - nMin < 0.65f, "Gyro filter attenuates +/-1.2 deg noise");

        // 3. Fast 180 deg/s sweep tracks within 6 deg after 0.25 s.
        var sweepFilter = new GyroAxisFilter();
        float swept = 0f;
        for (int f = 0; f <= 15; f++)
        {
            bool newPacket = f % 3 == 0;
            float raw = (f / 3) * packetDt * 180f;
            swept = sweepFilter.Step(raw, newPacket, packetDt, frameDt, (f % 3) * frameDt, minCutoff, beta, dCutoff, deadband, false);
        }
        Require(Mathf.Abs(45f - swept) < 6f, "Gyro filter tracks fast 180 deg/s sweep without excessive lag");

        // 4. +/-180 deg yaw wrap-around takes the shortest path without swinging through 0 deg.
        var wrapFilter = new GyroAxisFilter();
        wrapFilter.Step(179f, true, packetDt, frameDt, 0f, minCutoff, beta, dCutoff, deadband, true);
        float yaw = 179f;
        for (int f = 1; f <= 30; f++)
        {
            bool newPacket = f % 3 == 0;
            yaw = wrapFilter.Step(-179f, newPacket, packetDt, frameDt, (f % 3) * frameDt, minCutoff, beta, dCutoff, deadband, true);
            Require(Mathf.Abs(yaw) > 170f, "Gyro yaw filter wraps across +/-180 boundary");
        }
        Require(Mathf.Abs(Mathf.DeltaAngle(yaw, -179f)) < 1f, "Gyro yaw filter converges after wrap");

        // 5. Reset snaps immediately on next valid sample and ignores NaN.
        wrapFilter.Reset();
        float snapped = wrapFilter.Step(35f, true, packetDt, frameDt, 0f, minCutoff, beta, dCutoff, deadband, false);
        Require(Mathf.Abs(snapped - 35f) < 0.001f, "Gyro filter snaps immediately after Reset");
        float afterNan = wrapFilter.Step(float.NaN, true, packetDt, frameDt, 0f, minCutoff, beta, dCutoff, deadband, false);
        Require(Mathf.Abs(afterNan - 35f) < 0.001f, "Gyro filter ignores NaN samples");
    }
    static void Require(bool condition, string reason) { if (!condition) throw new Exception("Integration verification failed: " + reason); }
}
