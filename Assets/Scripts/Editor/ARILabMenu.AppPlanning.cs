using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using AriManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ARILab.EditorTools
{
    public static partial class ARILabMenu
    {
        const string AppReferencePath = "Assets/Scenes/ARI_Exhibition.unity";

        [Serializable] sealed class AppSettings { public string appUrl, tokenFile; }
        [Serializable] sealed class AppExhibit
        {
            public int order;
            public string exhibitId, title;
            public float x, z, yawDeg, tourRank;
        }
        [Serializable] sealed class AppSnapshot { public AppExhibit[] stops; }
        [Serializable] sealed class AppReference
        {
            public string name, revision;
            public AppExhibit[] stops;
        }
        [Serializable] sealed class AppRegistration { public string workerId; public AppReference reference; }
        [Serializable] sealed class AppJob { public string id, kind, requestId; }
        [Serializable] sealed class AppPoll { public AppJob job; public bool registered; }
        [Serializable] sealed class AppCalculateJob { public AriPlanningRequest payload; }
        [Serializable] sealed class AppCalculatePoll { public AppCalculateJob job; }
        [Serializable] sealed class AppApplyJob { public AriApprovedPlan payload; }
        [Serializable] sealed class AppApplyPoll { public AppApplyJob job; }
        [Serializable] sealed class AppCalculateCompletion { public bool ok = true; public AriPlanningResult result; }
        [Serializable] sealed class AppApplied
        {
            public string format = "ari-exhibition-apply-result-v1";
            public string requestId, sceneName, sceneRevision;
        }
        [Serializable] sealed class AppApplyCompletion { public bool ok = true; public AppApplied result; }
        [Serializable] sealed class AppJobFailure { public bool ok; public string error; }

        static HttpClient appClient;
        static string appToken, appOrigin, appRegistered, appLastWarning;
        static readonly string appWorkerId = Guid.NewGuid().ToString("N");
        static AppReference appReference;
        static DateTime appReferenceWriteTime;
        static double appNextPoll;
        static bool appPolling;

        [InitializeOnLoadMethod]
        static void StartAppPlanning()
        {
            EditorApplication.update -= PollAppPlanning;
            EditorApplication.update += PollAppPlanning;
        }

        static bool TryAppSettings()
        {
            if (appClient != null) return true;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "UserSettings", "ARIAppConnection.json"));
            if (!File.Exists(path)) return false;
            var settings = JsonUtility.FromJson<AppSettings>(File.ReadAllText(path));
            if (!Uri.TryCreate(settings?.appUrl, UriKind.Absolute, out var uri) || !uri.IsLoopback || uri.Scheme != "http")
                throw new FormatException("ARI 사용 설정에는 이 PC의 HTTP 앱 주소가 필요합니다.");
            appToken = File.ReadAllText(settings.tokenFile).Trim();
            if (string.IsNullOrEmpty(appToken)) throw new FormatException("ARI 앱 연결 토큰이 비어 있습니다.");
            appOrigin = uri.GetLeftPart(UriPartial.Authority);
            appClient = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
            {
                Timeout = TimeSpan.FromSeconds(5)
            };
            return true;
        }

        static bool IsAppReferenceReady(Scene scene) =>
            SceneManager.sceneCount == 1 && scene.path == AppReferencePath && !scene.isDirty;

        static AppReference CurrentAppReference(Scene scene)
        {
            string fullPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", scene.path));
            DateTime writeTime = File.GetLastWriteTimeUtc(fullPath);
            if (appReference != null && writeTime == appReferenceWriteTime) return appReference;
            BuildAppExport(scene, out var json, out var revision, out _);
            File.WriteAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "UserSettings", "ARIControlMap.json")), json);
            var snapshot = JsonUtility.FromJson<AppSnapshot>(json);
            var works = new Dictionary<int, Exhibit>();
            foreach (var exhibit in SceneQuery.FindAll<Exhibit>()) works.Add(exhibit.order, exhibit);
            if (snapshot?.stops == null || snapshot.stops.Length == 0)
                throw new InvalidOperationException("참조 씬에 작품이 없습니다.");
            foreach (var stop in snapshot.stops)
            {
                stop.exhibitId = "ex-" + stop.order;
                stop.title = works[stop.order].titleKo;
            }
            appReferenceWriteTime = writeTime;
            appReference = new AppReference { name = scene.name, revision = revision, stops = snapshot.stops };
            return appReference;
        }

        static async void PollAppPlanning()
        {
            if (appPolling || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                EditorApplication.timeSinceStartup < appNextPoll) return;
            appPolling = true;
            appNextPoll = EditorApplication.timeSinceStartup + 1;
            try
            {
                if (!TryAppSettings()) return;
                var scene = SceneManager.GetActiveScene();
                bool ready = IsAppReferenceReady(scene);
                var reference = ready ? CurrentAppReference(scene) : null;
                if (reference != null && reference.revision != appRegistered)
                {
                    await SendAppRequest("/api/unity/planning/register", JsonUtility.ToJson(
                        new AppRegistration { workerId = appWorkerId, reference = reference }));
                    appRegistered = reference.revision;
                }
                string flag = ready ? "1" : "0";
                string answer = await SendAppRequest("/api/unity/planning?workerId=" + appWorkerId +
                    "&canCalculate=" + flag + "&canApply=" + flag);
                var poll = JsonUtility.FromJson<AppPoll>(answer);
                if (poll?.registered != true) appRegistered = null;
                if (!string.IsNullOrEmpty(poll?.job?.id))
                {
                    string completion;
                    try { completion = ExecuteAppJob(poll.job, answer); }
                    catch (Exception error) { completion = JsonUtility.ToJson(new AppJobFailure { error = error.Message }); }
                    for (int attempt = 1; ; attempt++)
                    {
                        try
                        {
                            await SendAppRequest("/api/unity/planning/" + poll.job.id + "/complete", completion);
                            break;
                        }
                        catch (HttpRequestException) when (attempt < 3) { await Task.Delay(700); }
                        catch (TaskCanceledException) when (attempt < 3) { await Task.Delay(700); }
                    }
                }
                appLastWarning = null;
            }
            catch (Exception error)
            {
                if (appLastWarning != error.Message)
                {
                    appLastWarning = error.Message;
                    Debug.LogWarning("[ARI App Planning] " + error.Message);
                }
            }
            finally { appPolling = false; }
        }

        static string ExecuteAppJob(AppJob job, string answer)
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || !IsAppReferenceReady(scene))
                throw new InvalidOperationException("ARI_Exhibition 씬을 열고 편집 모드에서 저장한 뒤 다시 계산하세요.");
            var reference = CurrentAppReference(scene);
            try
            {
                if (job.kind == "calculate")
                {
                    var req = JsonUtility.FromJson<AppCalculatePoll>(answer)?.job?.payload;
                    if (req?.requestId != job.requestId) throw new FormatException("계산 요청 번호가 일치하지 않습니다.");
                    AriPlanningExchange.ValidateRequest(req, reference.name, reference.revision);
                    var result = CalculateScenePlan(scene, req, reference.revision, out _, out _);
                    return JsonUtility.ToJson(new AppCalculateCompletion { result = result });
                }
                if (job.kind == "apply")
                {
                    var approved = JsonUtility.FromJson<AppApplyPoll>(answer)?.job?.payload;
                    if (approved?.request?.requestId != job.requestId) throw new FormatException("승인 요청 번호가 일치하지 않습니다.");
                    AriPlanningExchange.ValidateRequest(approved.request, reference.name, reference.revision);
                    var path = PlanScenePath(approved.request.exhibitionId, approved.request.requestId);
                    if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
                        throw new InvalidOperationException("이 요청의 계산용 씬을 찾을 수 없습니다.");
                    var planScene = EditorSceneManager.OpenScene(path);
                    var info = SceneQuery.FindFirst<AriPlanInfo>();
                    if (info == null || info.requestId != job.requestId)
                        throw new InvalidOperationException("계산용 씬의 요청 정보가 일치하지 않습니다.");
                    AriPlanningExchange.ValidateApproved(approved, info.referenceSceneName, info.appliedRevision);
                    var computed = JsonUtility.FromJson<AriPlanningResult>(info.resultJson);
                    if (JsonUtility.ToJson(computed) != JsonUtility.ToJson(approved.result))
                        throw new FormatException("승인 경로가 Unity에서 계산한 경로와 일치하지 않습니다.");
                    ApplyPlanToScene(planScene, info, approved, JsonUtility.ToJson(approved, true));
                    return JsonUtility.ToJson(new AppApplyCompletion
                    {
                        result = new AppApplied { requestId = job.requestId,
                            sceneName = approved.result.scene.name, sceneRevision = info.appliedRevision }
                    });
                }
                throw new FormatException("지원하지 않는 ARI 동선 작업입니다.");
            }
            finally
            {
                if (SceneManager.GetActiveScene().path != AppReferencePath)
                    EditorSceneManager.OpenScene(AppReferencePath);
            }
        }

        static async Task<string> SendAppRequest(string path, string payload = null)
        {
            using (var request = new HttpRequestMessage(payload == null ? HttpMethod.Get : HttpMethod.Post, appOrigin + path))
            {
                request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + appToken);
                request.Headers.TryAddWithoutValidation("X-ARI-Worker", appWorkerId);
                if (payload != null) request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                using (var response = await appClient.SendAsync(request))
                {
                    response.EnsureSuccessStatusCode();
                    return await response.Content.ReadAsStringAsync();
                }
            }
        }
    }
}
