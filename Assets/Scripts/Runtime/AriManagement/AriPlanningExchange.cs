using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AriManagement
{
    [Serializable] public sealed class AriPlanScene { public string name, revision; }
    [Serializable] public sealed class AriPlanBinding
    {
        public string exhibitId, installationExhibitId;
        public int unityOrder;
    }
    [Serializable] public sealed class AriPlannedStop
    {
        public string exhibitId;
        public int unityOrder;
        public float x, z, yawDeg;
        public bool stopCellBlocked;
    }
    [Serializable] public sealed class AriPlanSegment
    {
        public string from, to;
        public bool reachable;
        public AriPoint[] points;
    }
    [Serializable] public sealed class AriPlanWork
    {
        public string id, title, artist, year, description, touchText, imageUrl, videoUrl;
    }
    [Serializable] public sealed class AriPlanningRequest
    {
        public string format, requestId, exhibitionId, mapSource, placementOrientation;
        public AriPlanScene referenceScene;
        public AriInstallMap map;
        public AriPlanBinding[] bindings;
        public AriPlanWork[] works;
        public string[] visitOrder;
        public AriPlannedStop[] proposedStops;
    }
    [Serializable] public sealed class AriPlanningResult
    {
        public string format = "ari-exhibition-plan-result-v1";
        public string requestId, exhibitionId, mapId, referenceSceneRevision;
        public int mapRevision;
        public AriPlanScene scene;
        public AriPlannedStop[] stops;
        public AriPlanSegment[] segments;
    }
    [Serializable] public sealed class AriApprovedPlan
    {
        public string format, exhibitionId;
        public AriPlanningRequest request;
        public AriPlanningResult result;
    }

    // Implement this component in ARILab using its Exhibit, GridPlanner and DocentRoute APIs.
    public abstract class AriPlanningEngine : MonoBehaviour
    {
        public abstract AriPlanningResult Calculate(AriPlanningRequest request);
    }

    public static class AriPlanningExchange
    {
        public static AriPlanningRequest LoadRequest(string path, string sceneName, string sceneRevision)
        {
            var request = JsonUtility.FromJson<AriPlanningRequest>(File.ReadAllText(path));
            ValidateRequest(request, sceneName, sceneRevision);
            return request;
        }

        public static void ValidateRequest(AriPlanningRequest request, string sceneName, string sceneRevision)
        {
            if (request?.format != "ari-exhibition-plan-request-v1" || string.IsNullOrWhiteSpace(request.requestId) ||
                string.IsNullOrWhiteSpace(request.exhibitionId) || request.map?.schemaVersion != 1 ||
                request.map.units != "m" || request.map.axes != "unity-xz" ||
                request.map.origin == null || request.map.bounds?.min == null || request.map.bounds.max == null)
                throw new FormatException("Invalid ARI planning request or map.");
            if (string.IsNullOrWhiteSpace(sceneName) || string.IsNullOrWhiteSpace(sceneRevision) ||
                request.referenceScene?.name != sceneName || request.referenceScene.revision != sceneRevision)
                throw new FormatException("The reference Unity scene or layout revision changed.");
            if (request.works == null || request.works.Length == 0 || request.bindings?.Length != request.works.Length ||
                request.visitOrder?.Length != request.works.Length)
                throw new FormatException("Each work needs an installation placement and a Unity exhibit binding.");
            if (request.proposedStops != null && request.proposedStops.Length != 0 && request.proposedStops.Length != request.works.Length)
                throw new FormatException("Proposed stops must include every work in visit order.");

            var placements = new Dictionary<string, AriPlacement>();
            foreach (var placement in request.map.exhibitPlacements ?? Array.Empty<AriPlacement>())
                if (placement == null || placement.position == null || string.IsNullOrWhiteSpace(placement.exhibitId) || !placements.TryAdd(placement.exhibitId, placement))
                    throw new FormatException("Invalid installation exhibit placements.");
            var workIds = new HashSet<string>();
            var orders = new HashSet<int>();
            var usedPlacements = new HashSet<string>();
            for (int i = 0; i < request.works.Length; i++)
            {
                var work = request.works[i];
                var binding = request.bindings[i];
                if (work == null || string.IsNullOrWhiteSpace(work.id) || !workIds.Add(work.id) ||
                    binding == null || binding.exhibitId != work.id || request.visitOrder[i] != work.id ||
                    binding.unityOrder < 0 || (binding.unityOrder > 0 && !orders.Add(binding.unityOrder)) ||
                    string.IsNullOrEmpty(binding.installationExhibitId) || !placements.ContainsKey(binding.installationExhibitId) || !usedPlacements.Add(binding.installationExhibitId))
                    throw new FormatException("Duplicate or missing work mapping in the planning request.");
                var placement = placements[binding.installationExhibitId];
                if ((binding.unityOrder == 0 || request.placementOrientation == "installation-front-required") &&
                    (!placement.hasYaw || !Finite(placement.yawDeg)))
                    throw new FormatException("설치 맵에 작품 " + work.id + "의 정면 방향이 필요합니다.");
                if (request.proposedStops?.Length > 0)
                {
                    var proposed = request.proposedStops[i];
                    if (proposed == null || proposed.exhibitId != work.id || !InsideMap(request.map, proposed.x, proposed.z) ||
                        !Finite(proposed.yawDeg) || proposed.yawDeg < 0 || proposed.yawDeg >= 360)
                        throw new FormatException("Invalid proposed stop.");
                }
            }
        }

        public static void SaveResult(string path, AriPlanningRequest request, AriPlanningResult result)
        {
            ValidateResult(request, result, false);
            File.WriteAllText(path, JsonUtility.ToJson(result, true));
        }

        public static void ValidateResult(AriPlanningRequest request, AriPlanningResult result, bool requireReachable)
        {
            if (result?.format != "ari-exhibition-plan-result-v1" || result.requestId != request.requestId ||
                result.exhibitionId != request.exhibitionId || result.mapId != request.map.mapId ||
                result.mapRevision != request.map.revision || result.referenceSceneRevision != request.referenceScene.revision ||
                result.scene?.name != request.referenceScene.name || string.IsNullOrWhiteSpace(result.scene.revision) ||
                result.stops?.Length != request.works.Length || result.segments?.Length != request.works.Length + 1)
                throw new FormatException("The planning result does not match the request.");
            for (int i = 0; i < result.stops.Length; i++)
            {
                var stop = result.stops[i];
                if (stop == null || stop.exhibitId != request.visitOrder[i] || stop.unityOrder != request.bindings[i].unityOrder ||
                    !InsideMap(request.map, stop.x, stop.z) || !Finite(stop.yawDeg) || stop.yawDeg < 0 || stop.yawDeg >= 360)
                    throw new FormatException("Invalid planned stop.");
                if (requireReachable && stop.stopCellBlocked)
                    throw new FormatException("해설 위치가 막혀 있습니다. " + stop.exhibitId + "의 위치를 다시 계산하세요.");
                if (request.proposedStops?.Length > 0)
                {
                    var proposed = request.proposedStops[i];
                    if (Math.Abs(proposed.x - stop.x) > 0.001f || Math.Abs(proposed.z - stop.z) > 0.001f || Math.Abs(proposed.yawDeg - stop.yawDeg) > 0.001f)
                        throw new FormatException("The computed pose differs from the requested pose.");
                }
            }
            for (int i = 0; i < result.segments.Length; i++)
            {
                var segment = result.segments[i];
                string from = i == 0 ? "gathering" : request.visitOrder[i - 1];
                string to = i == result.stops.Length ? "exit" : request.visitOrder[i];
                if (segment == null || segment.from != from || segment.to != to || segment.points == null ||
                    (segment.reachable && segment.points.Length < 2) || (requireReachable && !segment.reachable))
                    throw new FormatException("Invalid or unreachable route segment.");
                foreach (var point in segment.points)
                    if (point == null || !InsideMap(request.map, point.x, point.z))
                        throw new FormatException("Invalid segment point.");
            }
        }

        public static AriApprovedPlan LoadApproved(string path, string appliedSceneName, string appliedSceneRevision)
        {
            var approved = JsonUtility.FromJson<AriApprovedPlan>(File.ReadAllText(path));
            ValidateApproved(approved, appliedSceneName, appliedSceneRevision);
            return approved;
        }

        public static void ValidateApproved(AriApprovedPlan approved, string appliedSceneName, string appliedSceneRevision)
        {
            if (approved?.format != "ari-exhibition-plan-approved-v1" || approved.request == null ||
                approved.exhibitionId != approved.request.exhibitionId)
                throw new FormatException("Invalid approved exhibition plan.");
            var reference = approved.request.referenceScene;
            ValidateRequest(approved.request, reference?.name, reference?.revision);
            ValidateResult(approved.request, approved.result, true);
            if (string.IsNullOrWhiteSpace(appliedSceneName) || string.IsNullOrWhiteSpace(appliedSceneRevision) ||
                approved.result.scene.name != appliedSceneName || approved.result.scene.revision != appliedSceneRevision)
                throw new FormatException("The approved route belongs to a different applied installation layout.");
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static bool InsideMap(AriInstallMap map, float x, float z) =>
            Finite(x) && Finite(z) && x >= map.bounds.min.x && x <= map.bounds.max.x && z >= map.bounds.min.z && z <= map.bounds.max.z;
    }
}
