// ARI Unity Lab - ExhibitionLayout: 실행 중(Play) 내비게이션이 쓰는 도면 값 모음
//   에디터 메뉴(ARILabMenu)의 도면 치수와 같은 값. 맵을 바꾸면 여기도 같이 고친다.
//   좌표: x = 서→동, z = 남→북 (m)
//
//   ■ 로봇 이동 규칙
//     Robot Station → (6 m 셔터) → Storage → (Storage 문) → Main Display → 라운지 집결.
//     Information 중 서쪽 로비(x 0~16)에는 들어가지 않는다. 라운지 · 서브디스플레이(x 16~26.5)는 Main 과 벽 없이 이어진 개방 구역 (2026-11-25)
//       - 경로 계획 지도(GridPlanner)에서 서쪽 로비 사각형을 막음 (RobotForbidden)
//       - LiDAR 스캔에 로비 경계를 "가상 벽" 으로 더함 (VirtualWalls) → Tangent Bug 가 그쪽으로 길을 찾지 않음
//     Tangent Bug 이동은 아래 관문(gate)을 차례로 지나며, 관문 사이의 길은 LiDAR·카메라로 직접 찾는다.
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public static class ExhibitionLayout
    {
        public const float Width = 66.5f, Depth = 34.1f, Split = 26.5f, StationSouth = 13.1f, StationNorth = 20.6f;

        /// <summary>라운지 · 서브디스플레이 구역 서쪽 끝 (그 서쪽은 Information 로비)</summary>
        public const float LoungeWest = 16f;
        /// <summary>로봇 금지 구역: Information 서쪽 로비 (x 0~16, z 0~13.1) + 벽 두께 여유. 라운지 · 서브디스플레이 쪽은 Main 과 개방</summary>
        public static readonly Rect InfoArea = new Rect(-1f, -1f, LoungeWest + 1f, StationSouth + 1f + 0.2f);
        public static List<Rect> RobotForbidden { get { return new List<Rect> { InfoArea }; } }

        /// <summary>로봇 스캔에 더하는 가상 벽 (로비 경계). 문이 열려 있어도 로봇에게는 벽으로 보인다</summary>
        public static readonly Vector2[] VirtualWalls =
        {
            new Vector2(-0.5f, StationSouth), new Vector2(Split, StationSouth),       // Station ↔ Information (문 x 1.0~2.5 포함)
            new Vector2(LoungeWest, -0.5f), new Vector2(LoungeWest, StationSouth),    // 로비 ↔ 라운지 · 서브디스플레이 (바닥 경계)
        };

        // ---- 관문 (Tangent Bug 경유점). 문 폭이 좁은 구간은 벽 거리 기준을 낮춘다 (narrow)
        public static readonly Vector3 ShutterStationSide = new Vector3(13.6f, 0f, 17.6f);   // 셔터 x 10.6~16.6, 벽 z 20.6
        public static readonly Vector3 ShutterStorageSide = new Vector3(13.6f, 0f, 23.4f);
        public static readonly Vector3 StorageDoorInside = new Vector3(24.4f, 0f, 21.9f);    // 문 z 21.0~22.8, 벽 x 26.5
        public static readonly Vector3 StorageDoorOutside = new Vector3(28.6f, 0f, 21.9f);

        // ---- 집결 지점: 라운지 (2026-11-25). 관람객은 소파 동쪽 빈 바닥(x 23.4~26.4, z 1.4~4.4)에 모이고,
        //      로봇은 라운지와 서브디스플레이 사이 통로(z 4.5~8.7)에서 관람객을 보고 선 뒤 함께 Main 으로 출발.
        //      소파는 x 17.35~22.85, z 0.9~4.45 — 집결 원과 0.5 m 이상 떨어짐
        public static readonly Vector3 GatherZoneCenter = new Vector3(24.9f, 0f, 2.9f);
        public const float GatherZoneRadius = 1.5f;
        /// <summary>집결 때 로봇이 서는 자리 (집결 구역을 정면으로 봄)</summary>
        public static readonly Vector3 GatherRobotPosition = new Vector3(25.2f, 0f, 6.7f);
        /// <summary>Main 에서 라운지로 들어가기 전 관문 (Station · Storage 벽 모서리 x 26.5, z 13.1 을 크게 돌아감)</summary>
        public static readonly Vector3 LoungeApproach = new Vector3(29.6f, 0f, 9.0f);
        public static Quaternion GatherRobotRotation
        {
            get { return Quaternion.LookRotation(NavMath.Flat(GatherZoneCenter - GatherRobotPosition).normalized, Vector3.up); }
        }

        public struct Gate
        {
            public Vector3 position;
            public bool narrow;      // true = 문 통과 구간 (벽 거리 기준 완화)
            public string name;
            public Gate(Vector3 p, bool n, string s) { position = p; narrow = n; name = s; }
        }

        /// <summary>도크 → 메인 전시장 (Station → 셔터 → Storage → 문 → Main)</summary>
        public static List<Gate> GatesStationToMain()
        {
            return new List<Gate>
            {
                new Gate(ShutterStationSide, false, "셔터 앞 (Station)"),
                new Gate(ShutterStorageSide, false, "셔터 뒤 (Storage)"),
                new Gate(StorageDoorInside, false, "Storage 문 안"),
                new Gate(StorageDoorOutside, true, "Storage 문 밖 (Main)"),
            };
        }

        /// <summary>집결 위치가 라운지(Main 서쪽 개방 구역)에 있으면 Main 에서 들어가는 관문</summary>
        public static bool GatherInLounge(Vector3 gatherRobot) { return gatherRobot.x < Split && gatherRobot.z < StationSouth; }

        /// <summary>메인 전시장 → 도크 앞 (역순)</summary>
        public static List<Gate> GatesMainToStation()
        {
            return new List<Gate>
            {
                new Gate(StorageDoorOutside, false, "Storage 문 밖 (Main)"),
                new Gate(StorageDoorInside, true, "Storage 문 안"),
                new Gate(ShutterStorageSide, false, "셔터 뒤 (Storage)"),
                new Gate(ShutterStationSide, false, "셔터 앞 (Station)"),
            };
        }

        public static bool InInfo(Vector3 p) { return p.x < Split && p.z < StationSouth; }
        /// <summary>라운지 · 서브디스플레이 (Main 과 개방된 Information 동쪽 부분)</summary>
        public static bool InLounge(Vector3 p) { return p.x >= LoungeWest && p.x < Split && p.z < StationSouth; }
    }
}
