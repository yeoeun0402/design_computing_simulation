// 아리 관리 앱 공용 설치 맵 · 전시 데이터 모델 (관리 앱 handoff Unity/AriExhibitionLoader.cs 의 데이터 클래스 부분을 그대로 옮김)
//   AriExhibitionLoader(씬 교체 로더) 본체는 AriControlBridge 에 의존해 이번 연결에는 넣지 않음
using System;
using UnityEngine;

namespace AriManagement
{
    [Serializable] public sealed class AriPoint { public float x; public float z; }
    [Serializable] public sealed class AriBounds { public AriPoint min; public AriPoint max; }
    [Serializable] public sealed class AriWall { public string id; public string kind; public AriPoint from; public AriPoint to; public float thickness; }
    [Serializable] public sealed class AriArea { public string id; public AriPoint[] footprint; }
    [Serializable] public sealed class AriPlacement
    {
        public string exhibitId, kind;
        public AriPoint position;
        public bool hasYaw;
        public float yawDeg;
    }
    [Serializable] public sealed class AriMapAnchor { public string id; public AriPoint position; public float yawDeg; }
    [Serializable] public sealed class AriWork
    {
        public int order;
        public string id, title, artist, year, description, touchText, imageUrl, videoUrl;
    }
    [Serializable] public sealed class AriStop { public string exhibitId; public float x, z, yawDeg; }
    [Serializable] public sealed class AriRoute { public string status, mapId; public int mapRevision; public AriStop[] stops; }
    [Serializable] public sealed class AriInstallMap
    {
        public int schemaVersion, revision;
        public string mapId, units, axes;
        public AriPoint origin;
        public AriBounds bounds;
        public AriWall[] walls, doors;
        public AriArea[] plinths, noGoZones;
        public AriPlacement[] exhibitPlacements;
        public AriMapAnchor[] docks, gatheringPoints;
    }
    [Serializable] public sealed class AriExhibitionPackage
    {
        public int schemaVersion;
        public string exhibitionId;
        public AriInstallMap map;
        public AriWork[] works;
        public AriRoute route;
    }
}
