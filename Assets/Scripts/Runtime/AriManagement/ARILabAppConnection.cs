using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace ARILab
{
    // The scene discovers its robot components when Play starts.
    [DefaultExecutionOrder(1000)]
    public sealed class ARILabAppConnection : MonoBehaviour
    {
        [Serializable] private sealed class Settings { public string controlUrl, tokenFile; [NonSerialized] public string token; }
        [Serializable] private sealed class SceneMap
        {
            public string format;
            public SceneMapGeometry map;
        }
        [Serializable] private sealed class SceneMapGeometry
        {
            public AriManagement.AriPoint origin;
            public AriManagement.AriBounds bounds;
        }
        [Serializable] private sealed class Command
        {
            public string type, robotId;
            public float linearMps, angularRadps;
        }
        [Serializable] private sealed class RobotState
        {
            public string robotId, activity, tourStep, currentExhibit, led;
            public float x, z, yawDeg, battery, nearestPersonM;
            public bool stopped, canDrive;
        }
        [Serializable] private sealed class Bounds
        {
            public float minX = 0, minZ = 0, maxX = 66.5f, maxZ = 34.1f;
        }
        [Serializable] private sealed class Telemetry
        {
            public string type = "telemetry";
            public RobotState[] robots;
            public Bounds bounds = new Bounds();
        }
        private sealed class Robot
        {
            public RobotController controller;
            public ARINavigator navigator;
            public bool ownsMotion;
            public double lastCommand = double.NegativeInfinity;
            public float linear, angular;
        }
        private sealed class Connection : IDisposable
        {
            public readonly ClientWebSocket socket = new ClientWebSocket();
            public readonly CancellationTokenSource cancel = new CancellationTokenSource();
            public readonly ConcurrentQueue<(string json, double received)> commands = new ConcurrentQueue<(string, double)>();
            public Task reader, writer;
            public bool announced;
            public bool mapSent;

            public void Dispose()
            {
                cancel.Cancel();
                socket.Dispose();
                cancel.Dispose();
                if (reader != null) _ = reader.ContinueWith(task => { _ = task.Exception; }, TaskScheduler.Default);
                if (writer != null) _ = writer.ContinueWith(task => { _ = task.Exception; }, TaskScheduler.Default);
            }
        }

        private static ARILabAppConnection instance;
        private readonly Dictionary<string, Robot> robots = new Dictionary<string, Robot>();
        private ScenarioSelector scenario;
        private Settings settings;
        private string sceneMapJson;
        private Bounds sceneBounds = new Bounds();
        private Connection connection;
        private double reconnectAt, telemetryAt;
        private bool quitting;
        private static double Now => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;
        private const double Timeout = 0.25;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Attach()
        {
            if (FindAnyObjectByType<RobotController>() == null) return;
            var existing = FindAnyObjectByType<ARILabAppConnection>();
            if (existing != null) return;
            new GameObject("ARI App Connection").AddComponent<ARILabAppConnection>();
        }

        private void Start()
        {
            instance = this;
            scenario = FindAnyObjectByType<ScenarioSelector>();
            foreach (var controller in FindObjectsByType<RobotController>())
            {
                if (controller.drive == null || controller.robotId < 1 || controller.robotId > 2) continue;
                string id = "ARI_" + controller.robotId;
                if (robots.ContainsKey(id))
                {
                    Debug.LogError("[ARI App] Duplicate robot ID: " + id, this);
                    enabled = false;
                    return;
                }
                var navigator = controller.GetComponent<ARINavigator>();
                if (navigator == null) navigator = controller.gameObject.AddComponent<ARINavigator>();
                robots.Add(id, new Robot { controller = controller, navigator = navigator });
            }
            try
            {
                string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "UserSettings", "ARIAppConnection.json"));
                if (!File.Exists(path)) { enabled = false; return; }
                settings = JsonUtility.FromJson<Settings>(File.ReadAllText(path));
                if (!Uri.TryCreate(settings?.controlUrl, UriKind.Absolute, out var uri) ||
                    !uri.IsLoopback || uri.Scheme != "ws" || uri.AbsolutePath != "/unity")
                    throw new FormatException("Invalid local control address.");
                settings.token = File.ReadAllText(settings.tokenFile).Trim();
                if (string.IsNullOrWhiteSpace(settings.token)) throw new FormatException("Unity connection token is empty.");
                Application.runInBackground = true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[ARI App] Connection settings: " + error.Message, this);
                enabled = false;
                return;
            }
            try
            {
                string mapPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "UserSettings", "ARIControlMap.json"));
                if (File.Exists(mapPath))
                {
                    string json = File.ReadAllText(mapPath);
                    var snapshot = JsonUtility.FromJson<SceneMap>(json);
                    if (snapshot?.format == "ari-unity-scene-v1" && snapshot.map?.bounds?.min != null &&
                        snapshot.map.bounds.max != null && snapshot.map.origin != null)
                    {
                        sceneMapJson = json;
                        var map = snapshot.map;
                        sceneBounds = new Bounds {
                            minX = map.origin.x + map.bounds.min.x, minZ = map.origin.z + map.bounds.min.z,
                            maxX = map.origin.x + map.bounds.max.x, maxZ = map.origin.z + map.bounds.max.z,
                        };
                    }
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[ARI App] Scene map: " + error.Message, this);
            }
        }

        private void Update()
        {
            double now = Now;
            var active = connection;
            if (active == null)
            {
                if (settings != null && !quitting && now >= reconnectAt) Connect();
                return;
            }
            if (active.reader.IsCompleted || active.writer?.IsFaulted == true)
            {
                string reason = (active.reader.Exception ?? active.writer?.Exception)?.GetBaseException().Message;
                Disconnect();
                reconnectAt = now + 3;
                Debug.LogWarning("[ARI App] Disconnected. Retrying in 3 seconds. " + reason, this);
                return;
            }
            if (active.socket.State != WebSocketState.Open) return;
            if (!active.announced)
            {
                active.announced = true;
                Debug.Log("[ARI App] Connected to management app. Robots: " + robots.Count, this);
            }
            while (active.commands.TryDequeue(out var frame))
            {
                try { Dispatch(JsonUtility.FromJson<Command>(frame.json), frame.received, now); }
                catch (Exception error) { Debug.LogWarning("[ARI App] Command rejected: " + error.Message, this); }
            }
            if (active.writer?.IsCompleted == false) return;
            if (!active.mapSent && sceneMapJson != null)
            {
                active.mapSent = true;
                var mapBytes = Encoding.UTF8.GetBytes(sceneMapJson);
                active.writer = active.socket.SendAsync(new ArraySegment<byte>(mapBytes), WebSocketMessageType.Text, true, active.cancel.Token);
                return;
            }
            if (now < telemetryAt) return;
            telemetryAt = now + 0.1;
            var states = new List<RobotState>();
            foreach (var pair in robots)
            {
                var rc = pair.Value.controller;
                var position = rc.transform.position;
                var tour = scenario != null && scenario.ScenarioRobot == rc ? scenario.docent : null;
                states.Add(new RobotState
                {
                    robotId = pair.Key, x = position.x, z = position.z, yawDeg = rc.transform.eulerAngles.y,
                    battery = rc.battery, nearestPersonM = float.IsInfinity(rc.NearestPerson) ? -1 : rc.NearestPerson,
                    stopped = rc.EmergencyLatched, canDrive = pair.Value.navigator != null,
                    activity = rc.CurrentActivity.ToString(), led = rc.led != null ? rc.led.Current.ToString() : "",
                    tourStep = tour != null ? tour.CurrentStep.ToString() : "Idle",
                    currentExhibit = tour != null && tour.CurrentExhibit != null ? tour.CurrentExhibit.titleKo : "",
                });
            }
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Telemetry { robots = states.ToArray(), bounds = sceneBounds }));
            active.writer = active.socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, active.cancel.Token);
        }

        private void FixedUpdate()
        {
            double now = Now;
            foreach (var robot in robots.Values)
            {
                if (!robot.ownsMotion) continue;
                var drive = robot.controller.drive;
                if (connection?.socket.State != WebSocketState.Open || robot.controller.EmergencyLatched || now - robot.lastCommand >= Timeout)
                {
                    drive.StopImmediately();
                    continue;
                }
                float v = robot.linear, w = robot.angular;
                if (robot.navigator == null) { drive.StopImmediately(); continue; }
                robot.navigator.FilterAppCommand(ref v, ref w);
                if (robot.navigator.EmergencyActive || (robot.linear != 0 && v == 0)) drive.StopImmediately();
                drive.SetAppCommand(v, w);
            }
        }

        private void TakeControl(Robot robot)
        {
            if (robot.ownsMotion) return;
            if (scenario != null) scenario.StopScenario();
            if (robot.navigator != null) robot.navigator.Stop();
            robot.controller.drive.StopImmediately();
            robot.controller.drive.AppControlActive = true;
            robot.controller.CurrentActivity = RobotController.Activity.Manual;
            robot.controller.ProximityAlerts = true;
            robot.ownsMotion = true;
        }

        private void Dispatch(Command command, double received, double now)
        {
            if (command?.robotId == null || !robots.TryGetValue(command.robotId, out var robot)) return;
            if (command.type == "emergencyStop")
            {
                robot.controller.EmergencyLatched = true;
                Halt(robot);
                return;
            }
            if (command.type == "resume")
            {
                // Allow a delayed explicit acknowledgement without carrying over motion input.
                if (now - received >= 2.0) return;
                Halt(robot);
                robot.controller.EmergencyLatched = false;
                Debug.Log("[ARI App] Emergency stop cleared for " + command.robotId, this);
                return;
            }
            if (now - received >= Timeout) return;
            if (command.type != "drive" || float.IsNaN(command.linearMps) || float.IsNaN(command.angularRadps) ||
                Math.Abs(command.linearMps) > 0.7f || Math.Abs(command.angularRadps) > 1.25f) return;
            if (command.linearMps == 0 && command.angularRadps == 0) { if (robot.ownsMotion) Halt(robot); return; }
            if (robot.controller.EmergencyLatched) return;
            TakeControl(robot);
            robot.linear = command.linearMps;
            robot.angular = command.angularRadps;
            robot.lastCommand = received;
        }

        private static void Halt(Robot robot)
        {
            robot.linear = robot.angular = 0;
            robot.lastCommand = double.NegativeInfinity;
            robot.controller.drive.StopImmediately();
        }

        /// <summary>관리 앱과 연결돼 있는지 (읽기 전용, 시연용 패널 상태 표시용)</summary>
        public static bool IsConnected
        {
            get
            {
                var active = instance != null ? instance.connection : null;
                return active != null && active.announced && active.socket.State == WebSocketState.Open;
            }
        }

        public static void ReleaseForTour()
        {
            if (instance == null) return;
            foreach (var robot in instance.robots.Values)
            {
                if (!robot.ownsMotion) continue;
                Halt(robot);
                robot.controller.drive.AppControlActive = false;
                robot.ownsMotion = false;
            }
        }

        private void Connect()
        {
            var active = new Connection();
            active.socket.Options.SetRequestHeader("Authorization", "Bearer " + settings.token);
            connection = active;
            var cancel = active.cancel.Token;
            active.reader = Task.Run(() => Receive(active, new Uri(settings.controlUrl), cancel));
        }

        private static async Task Receive(Connection active, Uri endpoint, CancellationToken cancel)
        {
            await active.socket.ConnectAsync(endpoint, cancel);
            byte[] bytes = new byte[4096];
            using (var stream = new MemoryStream())
            {
                while (!cancel.IsCancellationRequested && active.socket.State == WebSocketState.Open)
                {
                    var part = await active.socket.ReceiveAsync(new ArraySegment<byte>(bytes), cancel);
                    if (part.MessageType == WebSocketMessageType.Close) return;
                    if (part.MessageType != WebSocketMessageType.Text || stream.Length + part.Count > 4096)
                        throw new InvalidDataException("Invalid control message.");
                    stream.Write(bytes, 0, part.Count);
                    if (!part.EndOfMessage) continue;
                    if (active.commands.Count >= 64) throw new InvalidDataException("Too many control messages.");
                    active.commands.Enqueue((Encoding.UTF8.GetString(stream.ToArray()), Now));
                    stream.SetLength(0);
                }
            }
        }

        private void Disconnect()
        {
            foreach (var robot in robots.Values)
            {
                if (!robot.ownsMotion) continue;
                Halt(robot);
                robot.controller.drive.AppControlActive = false;
                robot.ownsMotion = false;
            }
            var active = connection;
            connection = null;
            active?.Dispose();
        }

        private void OnApplicationQuit() { quitting = true; Disconnect(); }
        private void OnDisable() { Disconnect(); if (instance == this) instance = null; }
    }
}
