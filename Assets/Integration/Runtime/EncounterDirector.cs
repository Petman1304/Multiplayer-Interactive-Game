using UnityEngine;

namespace Getaway.Integration
{
    public enum WaveAdmission : byte { Pending, Ready, Skip }
    public static class EncounterDirector
    {
        public static WaveAdmission Schedule(RouteDefinition route, RoundState state, long circuit, int index,
            RoadThreat[] admission, int existingCount, RoadThreat[] wave, bool[] reachable, bool[] reachableNext,
            float policeCooldownUntil, out int count)
        {
            count = 0;
            if (route.Encounters.Length == 0) return WaveAdmission.Pending;
            var entry = route.Encounters[index];
            double anchor = circuit * route.Length + entry.Distance;
            bool police = entry.Kind == EncounterKind.Police;
            if (state.Distance < anchor - (police ? 0 : state.Speed * 6)) return WaveAdmission.Pending;
            double following = circuit * route.Length + (index + 1 < route.Encounters.Length
                ? route.Encounters[index + 1].Distance : route.Length + route.Encounters[0].Distance);
            double local = state.Distance - circuit * route.Length;
            bool recovery = entry.Kind == EncounterKind.Recovery;
            bool pickup = recovery || entry.Kind == EncounterKind.Shield;
            bool expired = state.Distance > System.Math.Min(anchor + 100, following - 55)
                || (!pickup && local >= 1500);
            if (!expired)
            {
                int active = existingCount, obstacles = existingCount, trafficAhead = 0; bool chasing = false;
                for (int i = 0; i < existingCount; i++)
                {
                    var t = admission[i]; chasing |= t.Kind == ThreatKind.Police;
                    if (t.Kind == ThreatKind.Traffic && t.RouteDistance > state.Distance) trafficAhead++;
                }
                bool suppressed = !pickup && route.NearBendBoundary(state.Distance);
                suppressed |= !pickup && !police && Mathf.Abs(state.LateralSpeed - RouteGeometry.CurveDrift(route, state.Distance, state.Speed)) > 1;
                suppressed |= police && (chasing || state.Elapsed < policeCooldownUntil || trafficAhead > 1);
                suppressed |= chasing && (entry.Kind == EncounterKind.Staggered || entry.Kind == EncounterKind.LaneChange
                    || (entry.Kind == EncounterKind.SlowTraffic && trafficAhead >= 1) || entry.Kind == EncounterKind.BlockedLane);
                count = chasing && entry.Kind == EncounterKind.SlowTraffic ? 1 : EncounterDirector.Count(entry, circuit);
                if (!suppressed && active + count <= EncounterMotion.Budget(circuit))
                {
                    for (int part = 0; part < count; part++)
                    {
                        wave[part] = EncounterDirector.Activate(route, state.RouteSeed, circuit, index, part,
                            state.Distance, state.Speed, Mathf.Min(42, 22 + state.Elapsed * .065f + .39f));
                        admission[obstacles + part] = wave[part];
                    }
                    bool reserved = true;
                    // Pick a random starting lane, then try another lane pair if traffic
                    // occupies the spawn lane or the vehicle's lane-change corridor.
                    if (entry.Kind == EncounterKind.LaneChange
                        && !TryConfigureLaneChange(ref wave[0], admission, obstacles, state.RouteSeed, circuit, index))
                        return WaveAdmission.Pending;
                    if (entry.Kind == EncounterKind.LaneChange) admission[obstacles] = wave[0];
                    if (entry.Kind == EncounterKind.LaneChange && (route.NearBendBoundary(state.Distance + EncounterMotion.Travel(state.Speed, wave[0].SignalSeconds)))) reserved = false;
                    if (!reserved) { wave[0].Phase = ThreatPhase.Cruise; wave[0].TargetLane = wave[0].StartLane; admission[obstacles] = wave[0]; }
                    // A staggered wave must finish before the recovery stretch or following encounter.
                    bool fits = entry.Kind != EncounterKind.Staggered || wave[count - 1].RouteDistance + 10 <
                        System.Math.Min(circuit * route.Length + 1500, following - 25);
                    bool safe = pickup || police || (fits && EncounterMotion.SafeWave(route, state.Distance,
                        state.TruckX, state.Speed, admission, obstacles + count, 36, reachable, reachableNext));
                    if (safe && entry.Kind == EncounterKind.LaneChange && wave[0].Phase == ThreatPhase.Signalling)
                    {
                        var planned = admission[obstacles]; admission[obstacles].Phase = ThreatPhase.Cruise;
                        bool stationaryLaneSafe = EncounterMotion.SafeWave(route, state.Distance, state.TruckX, state.Speed,
                            admission, obstacles + count, 36, reachable, reachableNext);
                        admission[obstacles] = planned; safe = stationaryLaneSafe;
                    }
                    if (!safe && entry.Kind == EncounterKind.LaneChange)
                    {
                        wave[0].Phase = ThreatPhase.Cruise; wave[0].TargetLane = wave[0].StartLane; admission[obstacles] = wave[0];
                        safe = EncounterMotion.SafeWave(route, state.Distance, state.TruckX, state.Speed,
                            admission, obstacles + count, 36, reachable, reachableNext);
                    }
                    if (safe) return WaveAdmission.Ready;
                }
                return WaveAdmission.Pending; // Retry until expiration; never force an unsafe wave.
            }
            return WaveAdmission.Skip;
        }
        // Light traffic is independent of the authored cursor: a deferred set-piece must
        // not hold the entire city empty. It still shares admission, budgets and host authority.
        public static bool Ambient(RouteDefinition route, RoundState state, long circuit, int sequence, int authoredIndex,
            RoadThreat[] admission, int existingCount, bool[] reachable, bool[] reachableNext, out RoadThreat traffic)
        {
            traffic = default;
            double local = state.Distance - System.Math.Floor(state.Distance / route.Length) * route.Length;
            if (state.Speed < 18 || local < 30 || local >= 1650
                || existingCount >= EncounterMotion.Budget(circuit) - 2) return false;
            int ahead = 0; bool chasing = false;
            for (int i=0;i<existingCount;i++)
            {
                var t=admission[i]; chasing |= t.Kind==ThreatKind.Police;
                if(t.Kind==ThreatKind.Traffic && t.RouteDistance>state.Distance) ahead++;
            }
            if(ahead >= (chasing ? 1 : 2)) return false;
            if(route.Encounters.Length>0)
            {
                var authored=route.Encounters[authoredIndex];
                double at=circuit*route.Length+authored.Distance;
                if(at<state.Distance-100)at+=route.Length;
                double remaining=at-state.Distance;
                float reservation=authored.Kind==EncounterKind.Police ? 200 : 130;
                if(authored.Kind!=EncounterKind.Recovery && authored.Kind!=EncounterKind.Shield && authored.Kind!=EncounterKind.SlowTraffic
                    && remaining>=0 && remaining<reservation) return false;
            }
            float speed=Mathf.Clamp(state.Speed*.65f,14,28);
            float lead=Mathf.Max(EncounterMotion.Travel(state.Speed,6,Mathf.Min(42,22+state.Elapsed*.065f+.39f))-speed*6,
                EncounterMotion.Travel(state.Speed,4)-speed*4)+13;
            float lane=state.TruckX > .5f ? -5.2f : state.TruckX < -.5f ? 5.2f :
                Lane(state.RouteSeed,circuit,sequence+1009)<0 ? -5.2f : 5.2f;
            // Quiet zones still prohibit set-pieces. Light cruise traffic must leave the
            // truck's current corridor clear rather than introduce a forced lane change.
            if(route.NearBendBoundary(state.Distance) && Mathf.Abs(state.TruckX-lane)<4.9f)return false;
            traffic=new RoadThreat{Active=true,Kind=ThreatKind.Traffic,Health=2,Speed=speed,
                RouteDistance=state.Distance+lead,LaneOffset=lane,StartLane=lane,TargetLane=lane,Phase=ThreatPhase.Cruise};
            traffic.Z=lead;
            for(int i=0;i<existingCount;i++)
                if(!GetawayRules.IsPickup(admission[i].Kind) && admission[i].Kind!=ThreatKind.Police
                    && System.Math.Abs(admission[i].RouteDistance-traffic.RouteDistance)<55) return false;
            admission[existingCount]=traffic;
            return EncounterMotion.SafeWave(route,state.Distance,state.TruckX,state.Speed,admission,existingCount+1,36,reachable,reachableNext);
        }
        public static bool TryLaneChange(RouteDefinition route, RoundState state, long circuit, int sequence,
            RoadThreat[] admission, int existingCount, bool[] reachable, bool[] reachableNext,
            float truckSpeedRampRate, out RoadThreat traffic)
        {
            traffic = default;
            if (state.Speed < 18 || existingCount >= EncounterMotion.Budget(circuit)
                || route.NearBendBoundary(state.Distance)
                || Mathf.Abs(state.LateralSpeed - RouteGeometry.CurveDrift(route, state.Distance, state.Speed)) > 1) return false;
            for (int i = 0; i < existingCount; i++)
                if (admission[i].Active && admission[i].Kind == ThreatKind.Police) return false;

            int startLane = Lane(state.RouteSeed, circuit, sequence + 1301);
            int startIndex = startLane + 1;
            int targetIndex;
            if (startIndex == 0) targetIndex = 1;
            else if (startIndex == 2) targetIndex = 1;
            else targetIndex = Lane(state.RouteSeed, circuit, sequence + 1337) < 0 ? 0 : 2;
            float speed = Mathf.Clamp(state.Speed * .65f, 14, 28);
            float lead = Mathf.Max(
                EncounterMotion.Travel(state.Speed, 6, Mathf.Min(42, 22 + state.Elapsed * truckSpeedRampRate + .39f)) - speed * 6,
                EncounterMotion.Travel(state.Speed, 4) - speed * 4);
            float halfLength = (GetawayRules.TruckCollisionSize.z + GetawayRules.ThreatSize(ThreatKind.Traffic).z) * .5f;
            traffic = new RoadThreat
            {
                Active = true, Kind = ThreatKind.Traffic, Health = 2, Speed = speed,
                RouteDistance = state.Distance + lead + halfLength + 5,
                LaneOffset = startLane * 5.2f, StartLane = startLane * 5.2f,
                TargetLane = (targetIndex - 1) * 5.2f, Phase = ThreatPhase.Signalling,
                SignalSeconds = EncounterMotion.SignalTime, ChangeSeconds = EncounterMotion.ChangeTime
            };
            traffic.Z = (float)(traffic.RouteDistance - state.Distance);
            if (!TryConfigureLaneChange(ref traffic, admission, existingCount, state.RouteSeed, circuit, sequence)
                || route.NearBendBoundary(state.Distance + EncounterMotion.Travel(state.Speed, traffic.SignalSeconds)))
                return false;
            admission[existingCount] = traffic;
            if (!EncounterMotion.SafeWave(route, state.Distance, state.TruckX, state.Speed, admission,
                existingCount + 1, 36, reachable, reachableNext)) return false;
            var changing = traffic;
            traffic.Phase = ThreatPhase.Cruise;
            traffic.TargetLane = traffic.StartLane;
            admission[existingCount] = traffic;
            bool stationaryLaneSafe = EncounterMotion.SafeWave(route, state.Distance, state.TruckX, state.Speed,
                admission, existingCount + 1, 36, reachable, reachableNext);
            admission[existingCount] = changing;
            traffic = changing;
            return stationaryLaneSafe;
        }
        public static int Count(RouteEncounter encounter, long circuit) => (encounter.Kind == EncounterKind.Staggered || (encounter.Kind == EncounterKind.SlowTraffic && circuit > 0)) ? 2 : 1;
        static bool TryConfigureLaneChange(ref RoadThreat threat, RoadThreat[] admission, int existingCount,
            int seed, long circuit, int encounterIndex)
        {
            int preferredStart = Mathf.Clamp(Mathf.RoundToInt(threat.StartLane / 5.2f) + 1, 0, 2);
            int preferredTarget = Mathf.Clamp(Mathf.RoundToInt(threat.TargetLane / 5.2f) + 1, 0, 2);
            int startStep = Lane(seed, circuit, encounterIndex + 53) < 0 ? 1 : 2;
            for (int startTry = 0; startTry < 3; startTry++)
            {
                int start = (preferredStart + startTry * startStep) % 3;
                float startOffset = (start - 1) * 5.2f;
                if (LaneCorridorBlocked(admission, existingCount, threat.RouteDistance, startOffset, startOffset)) continue;
                for (int targetTry = 0; targetTry < 2; targetTry++)
                {
                    int firstAdjacent = start == 0 ? 1 : start == 2 ? 1 : 0;
                    int secondAdjacent = start == 1 ? 2 : -1;
                    int preferredAdjacent = preferredTarget == secondAdjacent ? secondAdjacent : firstAdjacent;
                    int otherAdjacent = preferredAdjacent == firstAdjacent ? secondAdjacent : firstAdjacent;
                    int target = targetTry == 0 ? preferredAdjacent : otherAdjacent;
                    if (target < 0) continue;
                    if (target == start) continue;
                    float targetOffset = (target - 1) * 5.2f;
                    if (LaneCorridorBlocked(admission, existingCount, threat.RouteDistance, startOffset, targetOffset)) continue;
                    threat.StartLane = threat.LaneOffset = startOffset;
                    threat.TargetLane = targetOffset;
                    return true;
                }
            }
            return false;
        }
        static bool LaneCorridorBlocked(RoadThreat[] admission, int existingCount, double routeDistance,
            float fromLane, float toLane)
        {
            float low = Mathf.Min(fromLane, toLane) - 2.8f;
            float high = Mathf.Max(fromLane, toLane) + 2.8f;
            for (int i = 0; i < existingCount; i++)
            {
                var other = admission[i];
                if (!other.Active || GetawayRules.IsPickup(other.Kind) || other.Kind == ThreatKind.Police) continue;
                if (System.Math.Abs(other.RouteDistance - routeDistance) < 55
                    && other.LaneOffset >= low && other.LaneOffset <= high) return true;
            }
            return false;
        }
        public static RoadThreat Activate(RouteDefinition route, int seed, long circuit, int index, int part, double distance, float speed, float cruiseSpeed = 0)
        {
            var e = route.Encounters[index]; var t = Threat(route, seed, circuit, index, part);
            if (e.Kind == EncounterKind.SlowTraffic && part > 0) t.LaneOffset = (t.LaneOffset < 0 ? 1 : -1) * 5.2f;
            t.Speed = t.Kind == ThreatKind.Traffic ? Mathf.Clamp(speed * (e.SpeedFraction > 0 ? e.SpeedFraction : .65f), 14, 28) : 0;
            if (e.Kind == EncounterKind.Staggered) { t.Kind = ThreatKind.Barricade; t.Speed = 0; t.Health = 1; }
            float halfLength = (GetawayRules.TruckCollisionSize.z + GetawayRules.ThreatSize(t.Kind).z) * .5f;
            float intendedLead = EncounterMotion.Travel(speed, 6, cruiseSpeed > 0 ? cruiseSpeed : speed + .39f) - t.Speed * 6;
            float minimumWarningLead = EncounterMotion.Travel(speed, 4) - t.Speed * 4;
            t.RouteDistance = distance + Mathf.Max(intendedLead, minimumWarningLead) + halfLength + 5 + part * speed * 6;
            t.StartLane = t.TargetLane = t.LaneOffset;
            if (e.Kind == EncounterKind.LaneChange)
            {
                int startLane = Lane(seed, circuit, index);
                int targetChoice = Lane(seed, circuit, index + 31) < 0 ? 0 : 1;
                int targetLane = targetChoice >= startLane + 1 ? targetChoice + 1 : targetChoice;
                t.LaneOffset = t.StartLane = startLane * 5.2f;
                t.TargetLane = (targetLane - 1) * 5.2f;
                t.Phase = ThreatPhase.Signalling;
                t.SignalSeconds = e.SignalSeconds > 0 ? e.SignalSeconds : EncounterMotion.SignalTime;
                t.ChangeSeconds = e.ChangeSeconds > 0 ? e.ChangeSeconds : EncounterMotion.ChangeTime;
            }
            if (e.Kind == EncounterKind.Police)
            { t.RouteDistance = distance - 40; t.Speed = speed; t.Health = 6; t.Phase = ThreatPhase.Approach; }
            t.Z = (float)(t.RouteDistance - distance); return t;
        }
        public static int Lane(int seed, long circuit, int index)
        {
            uint h = unchecked((uint)seed ^ (uint)circuit * 747796405u ^ (uint)index * 2891336453u);
            h = (h ^ (h >> 16)) * 2246822519u; return (int)((h ^ (h >> 13)) % 3) - 1;
        }
        public static RoadThreat Threat(RouteDefinition route, int seed, long circuit, int index, int part)
        {
            var encounter = route.Encounters[index];
            int lane = Lane(seed, circuit, index);
            if (encounter.Kind == EncounterKind.Staggered) { lane = lane < 0 ? -1 : 1; if (part > 0) lane = -lane; }
            var kind = encounter.Kind == EncounterKind.Recovery ? ThreatKind.Repair : encounter.Kind == EncounterKind.Shield ? ThreatKind.ShieldPack : encounter.Kind == EncounterKind.Police ? ThreatKind.Police :
                (encounter.Kind == EncounterKind.Staggered || encounter.Kind == EncounterKind.SlowTraffic || encounter.Kind == EncounterKind.LaneChange) ? ThreatKind.Traffic : ThreatKind.Barricade;
            return new RoadThreat { Active = true, Kind = kind, LaneOffset = lane * 5.2f,
                RouteDistance = circuit * route.Length + encounter.Distance + part * 45,
                Health = kind == ThreatKind.Police ? 3 : kind == ThreatKind.Traffic ? 2 : 1,
                Speed = kind == ThreatKind.Police ? 4 : kind == ThreatKind.Traffic ? 10 : 0 };
        }
        // Authoring contract only. Runtime admission validates complete moving waves, including
        // existing threats and current truck position; unsafe choices may be deferred or skipped.
        public static bool Validate(RouteDefinition route, int seed, long circuit, out string reason)
        {
            double previous = -1;
            foreach (var e in route.Encounters)
            {
                if (double.IsNaN(e.Distance) || double.IsInfinity(e.Distance) || e.Distance < 0 || e.Distance >= route.Length || e.Distance <= previous
                    || e.Kind < EncounterKind.BlockedLane || e.Kind > EncounterKind.Shield
                    || !GetawayRules.Finite(e.SpeedFraction) || e.SpeedFraction < 0 || e.SpeedFraction > 1
                    || !GetawayRules.Finite(e.SignalSeconds) || e.SignalSeconds < 0
                    || !GetawayRules.Finite(e.ChangeSeconds) || e.ChangeSeconds < 0)
                { reason = "Invalid encounter authoring data"; return false; }
                previous = e.Distance;
            }
            reason = "Ordered encounter anchors; moving corridors require runtime admission"; return true;
        }
    }
}
