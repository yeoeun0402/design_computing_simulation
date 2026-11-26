// ARI Unity Lab - 관리 앱 동선 계산용 씬의 신원 (ARI Lab 메뉴 11 이 기록, 메뉴 12 가 승인 파일과 대조)
using UnityEngine;

namespace AriManagement
{
    /// <summary>계산용 씬의 신원 (메뉴 11 이 기록, 메뉴 12 가 승인 파일과 대조)</summary>
    public sealed class AriPlanInfo : MonoBehaviour
    {
        public string referenceSceneName, referenceSceneRevision, referenceScenePath;
        public string requestId, exhibitionId, mapId;
        public int mapRevision;
        [Tooltip("새 설치 배치를 적용한 씬 버전 (결과 파일 scene.revision)")]
        public string appliedRevision;
        public string calculatedAt;
        [TextArea(3, 20)] public string resultJson;
        [TextArea(3, 20)] public string approvedJson;
        public string approvedAt;
    }
}
