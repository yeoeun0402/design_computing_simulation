// ARI Unity Lab - TabletDisplayServer: 아리 가슴 터치스크린 화면을 태블릿에 띄우기 (2026-11-27)
//   Play 하면 이 PC 에 작은 웹 서버가 켜진다 (기본 포트 8090). 같은 Wi-Fi 의 태블릿 브라우저(Safari · Chrome)에서
//   http://<이 PC 주소>:8090 을 열면 지금 선택된 로봇(도슨트 투어 중이면 투어 로봇)의 터치스크린 화면이 실시간으로 보이고,
//   태블릿을 누르면 Unity 속 아리 화면의 같은 자리를 누른 것과 같이 동작한다 (출발 · 질문 · 설문 버튼 등).
//   - 주소는 Play 시작 때 Console 과 Game 화면 위쪽에 나온다 (태블릿이 연결되면 화면 표시는 사라짐)
//   - 앱 설치 없음 · 같은 네트워크에서만. 태블릿 자동 잠금은 꺼 두기. 방화벽이 켜져 있으면 포트 8090 허용
//   - 태블릿이 보고 있을 때만 화면을 JPEG 로 만든다 (초당 최대 fps 장). 인코딩은 별도 스레드
//   Play 때 씬에 자동으로 붙는다 (씬 수정 없음). 끄려면 enabled 를 끄거나 TabletDisplayServer.Disabled = true
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace ARILab
{
    public class TabletDisplayServer : MonoBehaviour
    {
        public static bool Disabled;

        [Tooltip("웹 서버 포트 (사용 중이면 +1 ~ +5 시도)")] public int port = 8090;
        [Tooltip("태블릿으로 보내는 초당 최대 화면 수")] [Range(2, 30)] public int fps = 15;
        [Tooltip("JPEG 품질 (높을수록 선명 · 무거움)")] [Range(30, 95)] public int jpegQuality = 80;
        [Tooltip("Game 화면에 태블릿 주소 표시 (태블릿이 연결되면 사라짐)")] public bool showAddress = true;

        public int ActivePort { get; private set; }
        public string Url { get; private set; } = "";
        public int Viewers { get { lock (gate) { int n = 0; foreach (var kv in lastSeen) if (Now - kv.Value < 3.0) n++; return n; } } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Disabled || SceneQuery.FindFirst<ScenarioSelector>() == null || SceneQuery.FindFirst<TabletDisplayServer>() != null) return;
            new GameObject("TabletDisplayServer (태블릿 화면)").AddComponent<TabletDisplayServer>();
        }

        // ------------------------------------------------------------ 상태 (스레드 공유)
        readonly object gate = new object();
        byte[] latestJpeg;
        int frameNo;
        double lastRequest = -100;
        readonly Dictionary<string, double> lastSeen = new Dictionary<string, double>();
        readonly Queue<Vector2> taps = new Queue<Vector2>();
        string robotName = "", pageTitle = "";
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        static double Now { get { return clock.Elapsed.TotalSeconds; } }

        TcpListener listener;
        Thread acceptThread;
        volatile bool running;
        volatile bool encoding;

        ScenarioSelector selector;
        Texture2D readTex;
        float nextGrab;
        float startTime;

        // ============================================================ 시작 · 끝
        void OnEnable()
        {
            startTime = Time.unscaledTime;
            for (int p = port; p <= port + 5 && listener == null; p++)
            {
                try
                {
                    var l = new TcpListener(IPAddress.Any, p);
                    l.Start();
                    listener = l; ActivePort = p;
                }
                catch (Exception) { }
            }
            if (listener == null) { Debug.LogWarning("[태블릿] 포트 " + port + "~" + (port + 5) + " 를 열 수 없습니다"); return; }
            running = true;
            acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "ARI Tablet Server" };
            acceptThread.Start();
            var ips = LocalAddresses();
            Url = ips.Count > 0 ? "http://" + ips[0] + ":" + ActivePort : "http://<이 PC IP>:" + ActivePort;
            var all = new StringBuilder();
            foreach (var ip in ips) all.Append("  http://").Append(ip).Append(':').Append(ActivePort).Append('\n');
            Debug.Log("[태블릿] 아리 화면 서버 켜짐 — 같은 Wi-Fi 의 태블릿 브라우저에서 여세요:\n" + (all.Length > 0 ? all.ToString() : Url));
        }

        void OnDisable()
        {
            running = false;
            try { if (listener != null) listener.Stop(); } catch { }
            listener = null;
            if (readTex != null) Destroy(readTex);
            readTex = null;
        }

        void OnApplicationQuit() { OnDisable(); }

        static List<string> LocalAddresses()
        {
            var list = new List<string>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    string n = (ni.Name + " " + ni.Description).ToLowerInvariant();
                    bool virt = n.Contains("docker") || n.Contains("virtual") || n.Contains("vmware") || n.Contains("vbox") || n.Contains("br-") || n.Contains("veth") || n.Contains("hyper-v");
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string s = ua.Address.ToString();
                        if (s.StartsWith("127.") || s.StartsWith("169.254.")) continue;
                        if (virt) list.Add(s); else list.Insert(0, s);
                    }
                }
            }
            catch (Exception) { }
            return list;
        }

        // ============================================================ 메인 스레드: 화면 캡처 · 터치 적용
        RobotController CurrentRobot()
        {
            if (selector == null) selector = SceneQuery.FindFirst<ScenarioSelector>();
            if (selector == null) return SceneQuery.FindFirst<RobotController>();
            if (selector.docent != null && selector.docent.Running && selector.docent.Robot != null) return selector.docent.Robot;
            if (selector.ScenarioRobot != null) return selector.ScenarioRobot;
            return selector.Active;
        }

        void LateUpdate()
        {
            if (listener == null) return;
            var r = CurrentRobot();
            var scr = r != null ? r.screen : null;
            lock (gate)
            {
                robotName = r != null ? r.robotName : "";
                pageTitle = scr != null && scr.Page != null ? (scr.Page.title ?? "") : "";
                while (taps.Count > 0)
                {
                    var t = taps.Dequeue();
                    if (scr != null) scr.Click(Mathf.Clamp01(t.x), Mathf.Clamp01(t.y));
                }
            }
            bool watched;
            lock (gate) watched = Now - lastRequest < 3.0;
            if (!watched || encoding || Time.unscaledTime < nextGrab) return;
            var rt = scr != null ? scr.Texture : null;
            if (rt == null) return;
            nextGrab = Time.unscaledTime + 1f / Mathf.Max(2, fps);
            if (readTex == null || readTex.width != rt.width || readTex.height != rt.height)
            {
                if (readTex != null) Destroy(readTex);
                readTex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            }
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            readTex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            RenderTexture.active = prev;
            byte[] raw = readTex.GetRawTextureData();
            var fmt = readTex.graphicsFormat;
            int w = readTex.width, h = readTex.height, q = jpegQuality;
            encoding = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    byte[] jpg = ImageConversion.EncodeArrayToJPG(raw, fmt, (uint)w, (uint)h, 0, q);
                    lock (gate) { latestJpeg = jpg; frameNo++; }
                }
                catch (Exception e) { Debug.LogWarning("[태블릿] JPEG 변환 실패: " + e.Message); }
                finally { encoding = false; }
            });
        }

        void OnGUI()
        {
            if (SimHUD.HideHint || !showAddress || listener == null || Viewers > 0 || Time.unscaledTime - startTime > 25f) return;
            var st = new GUIStyle(GUI.skin.box) { fontSize = 15, alignment = TextAnchor.MiddleCenter, richText = true };
            var f = ARIFonts.Korean; if (f != null) st.font = f;
            string t = "태블릿에서 열기:  <b>" + Url + "</b>   (같은 Wi-Fi)";
            float w = Mathf.Min(Screen.width - 20f, 620f);
            GUI.Box(new Rect((Screen.width - w) * 0.5f, 8f, w, 30f), t, st);
        }

        // ============================================================ 서버 스레드
        void AcceptLoop()
        {
            while (running)
            {
                TcpClient c = null;
                try { c = listener.AcceptTcpClient(); }
                catch (Exception) { if (!running) break; continue; }
                var client = c;
                ThreadPool.QueueUserWorkItem(_ => Handle(client));
            }
        }

        void Handle(TcpClient c)
        {
            try
            {
                c.NoDelay = true;
                c.ReceiveTimeout = 3000; c.SendTimeout = 5000;
                using (var s = c.GetStream())
                {
                    string req = ReadHeaders(s);
                    if (req == null) return;
                    string line = req.Split('\n')[0].Trim();
                    string[] parts = line.Split(' ');
                    if (parts.Length < 2) return;
                    string method = parts[0], target = parts[1];
                    string path = target, query = "";
                    int qi = target.IndexOf('?');
                    if (qi >= 0) { path = target.Substring(0, qi); query = target.Substring(qi + 1); }
                    string who = ((IPEndPoint)c.Client.RemoteEndPoint).Address.ToString();

                    if (path == "/" || path == "/index.html") { Send(s, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Page)); return; }
                    if (path == "/frame.jpg")
                    {
                        byte[] jpg; int no;
                        lock (gate) { lastRequest = Now; lastSeen[who] = Now; jpg = latestJpeg; no = frameNo; }
                        if (jpg == null) { Send(s, 503, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("준비 중")); return; }
                        Send(s, 200, "image/jpeg", jpg, "X-Frame: " + no + "\r\n");
                        return;
                    }
                    if (path == "/tap")
                    {
                        float u = Q(query, "u"), v = Q(query, "v");
                        if (!float.IsNaN(u) && !float.IsNaN(v)) lock (gate) { taps.Enqueue(new Vector2(u, v)); lastSeen[who] = Now; }
                        Send(s, 204, "text/plain", new byte[0]);
                        return;
                    }
                    if (path == "/info")
                    {
                        string rn, pt;
                        lock (gate) { rn = robotName; pt = pageTitle; }
                        string json = "{\"robot\":\"" + Esc(rn) + "\",\"page\":\"" + Esc(pt) + "\"}";
                        Send(s, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));
                        return;
                    }
                    Send(s, 404, "text/plain", Encoding.UTF8.GetBytes("not found"));
                }
            }
            catch (Exception) { }
            finally { try { c.Close(); } catch { } }
        }

        static string ReadHeaders(NetworkStream s)
        {
            var sb = new StringBuilder();
            var buf = new byte[1];
            while (sb.Length < 8192)
            {
                int n = s.Read(buf, 0, 1);
                if (n <= 0) break;
                sb.Append((char)buf[0]);
                if (sb.Length >= 4 && sb[sb.Length - 1] == '\n' && sb[sb.Length - 2] == '\r' && sb[sb.Length - 3] == '\n' && sb[sb.Length - 4] == '\r') return sb.ToString();
            }
            return sb.Length > 0 ? sb.ToString() : null;
        }

        static void Send(NetworkStream s, int code, string type, byte[] body, string extra = "")
        {
            string status = code == 200 ? "OK" : code == 204 ? "No Content" : code == 404 ? "Not Found" : "Service Unavailable";
            string head = "HTTP/1.1 " + code + " " + status + "\r\nContent-Type: " + type + "\r\nContent-Length: " + body.Length +
                          "\r\nCache-Control: no-store\r\nAccess-Control-Allow-Origin: *\r\nConnection: close\r\n" + extra + "\r\n";
            byte[] h = Encoding.ASCII.GetBytes(head);
            s.Write(h, 0, h.Length);
            if (body.Length > 0) s.Write(body, 0, body.Length);
            s.Flush();
        }

        static float Q(string query, string key)
        {
            foreach (var kv in query.Split('&'))
            {
                int e = kv.IndexOf('=');
                if (e > 0 && kv.Substring(0, e) == key)
                {
                    float v;
                    if (float.TryParse(Uri.UnescapeDataString(kv.Substring(e + 1)), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) return v;
                }
            }
            return float.NaN;
        }

        static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " "); }

        // ============================================================ 태블릿 웹 페이지
        const string Page = @"<!doctype html>
<html lang=""ko""><head><meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width,initial-scale=1,maximum-scale=1,user-scalable=no,viewport-fit=cover"">
<meta name=""apple-mobile-web-app-capable"" content=""yes""><meta name=""mobile-web-app-capable"" content=""yes"">
<meta name=""apple-mobile-web-app-status-bar-style"" content=""black"">
<title>ARI 화면</title>
<style>
html,body{margin:0;height:100%;background:#000;overflow:hidden;touch-action:none;-webkit-user-select:none;user-select:none;-webkit-touch-callout:none}
#s{position:absolute;inset:0;width:100%;height:100%;object-fit:contain;-webkit-user-drag:none}
#st{position:absolute;left:12px;top:10px;font:14px -apple-system,'Noto Sans KR',sans-serif;color:#cfd6df;background:rgba(0,0,0,.5);padding:6px 10px;border-radius:8px;transition:opacity .6s}
#fs{position:absolute;right:12px;top:10px;font:14px -apple-system,sans-serif;color:#fff;background:rgba(255,255,255,.15);border:0;padding:8px 12px;border-radius:8px}
.rp{position:absolute;width:56px;height:56px;margin:-28px 0 0 -28px;border-radius:50%;border:3px solid rgba(255,255,255,.85);pointer-events:none;animation:r .45s ease-out forwards}
@keyframes r{from{transform:scale(.3);opacity:1}to{transform:scale(1.2);opacity:0}}
</style></head><body>
<img id=""s"" alt="""">
<div id=""st"">연결 중…</div><button id=""fs"">전체 화면</button>
<script>
const img=document.getElementById('s'),st=document.getElementById('st'),fs=document.getElementById('fs');
let prev=null,ok=false,hideT=0;
function status(t,keep){st.textContent=t;st.style.opacity=1;clearTimeout(hideT);if(!keep)hideT=setTimeout(()=>st.style.opacity=0,3000);}
async function loop(){
  const t0=performance.now();
  try{
    const r=await fetch('/frame.jpg?t='+Date.now(),{cache:'no-store'});
    if(r.status===200){const b=await r.blob();const u=URL.createObjectURL(b);
      await new Promise(res=>{img.onload=res;img.onerror=res;img.src=u;});
      if(prev)URL.revokeObjectURL(prev);prev=u;
      if(!ok){ok=true;info();}
    } else if(!ok) status('Unity 에서 Play 를 눌러 주세요…',true);
  }catch(e){ok=false;status('연결이 끊겼습니다 · 다시 연결 중…',true);await new Promise(r=>setTimeout(r,1000));}
  const dt=performance.now()-t0;setTimeout(loop,Math.max(0,60-dt));
}
async function info(){try{const j=await (await fetch('/info',{cache:'no-store'})).json();status((j.robot||'ARI')+' 화면 연결됨');}catch(e){}}
function rect(){const W=img.clientWidth,H=img.clientHeight,iw=img.naturalWidth||1200,ih=img.naturalHeight||800;
  const s=Math.min(W/iw,H/ih),w=iw*s,h=ih*s;return{x:(W-w)/2,y:(H-h)/2,w:w,h:h};}
img.addEventListener('pointerdown',e=>{
  e.preventDefault();const r=rect();const u=(e.clientX-r.x)/r.w,v=(e.clientY-r.y)/r.h;
  if(u<0||u>1||v<0||v>1)return;
  fetch('/tap?u='+u.toFixed(4)+'&v='+v.toFixed(4),{method:'POST'}).catch(()=>{});
  const d=document.createElement('div');d.className='rp';d.style.left=e.clientX+'px';d.style.top=e.clientY+'px';document.body.appendChild(d);setTimeout(()=>d.remove(),500);
});
document.addEventListener('contextmenu',e=>e.preventDefault());
fs.onclick=()=>{const el=document.documentElement;(el.requestFullscreen||el.webkitRequestFullscreen||function(){}).call(el);fs.style.display='none';};
document.addEventListener('fullscreenchange',()=>{if(!document.fullscreenElement)fs.style.display='';});
setInterval(()=>{if(ok)fetch('/info',{cache:'no-store'}).catch(()=>{});},5000);
loop();
</script></body></html>";
    }
}
