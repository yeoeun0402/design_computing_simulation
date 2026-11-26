// ARI Unity Lab - FrameWriter: 촬영 프레임을 영상 파일로 저장 (2026-11-19)
//   ffmpeg 가 있으면 → 프레임(RGBA)을 ffmpeg 표준 입력으로 보내 .mp4 (H.264, PowerPoint·카톡 등에서 바로 재생)
//   없으면        → Unity 에디터 MediaEncoder 로 .webm (VP8)
using System.Diagnostics;
using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor.Media;
#endif

namespace ARILab
{
    public abstract class FrameWriter : System.IDisposable
    {
        public abstract void Add(Texture2D frame);
        public abstract void Dispose();

        static bool? hasFfmpeg;
        static string ffmpegPath = "ffmpeg";

        public static bool HasFfmpeg
        {
            get
            {
                if (hasFfmpeg.HasValue) return hasFfmpeg.Value;
                hasFfmpeg = false;
                foreach (var p in new[] { "/usr/bin/ffmpeg", "/usr/local/bin/ffmpeg", "/opt/homebrew/bin/ffmpeg" })
                    if (File.Exists(p)) { ffmpegPath = p; hasFfmpeg = true; break; }
                return hasFfmpeg.Value;
            }
        }

        /// <summary>dir/name.mp4 (ffmpeg) 또는 dir/name.webm 을 연다</summary>
        public static FrameWriter Open(string dir, string name, int w, int h, int fps, out string path)
        {
            if (HasFfmpeg)
            {
                path = Path.Combine(dir, name + ".mp4");
                if (File.Exists(path)) File.Delete(path);
                return new FfmpegWriter(ffmpegPath, path, w, h, fps);
            }
#if UNITY_EDITOR
            path = Path.Combine(dir, name + ".webm");
            if (File.Exists(path)) File.Delete(path);
            return new UnityWriter(path, w, h, fps);
#else
            throw new System.NotSupportedException("ffmpeg 없음");
#endif
        }

        class FfmpegWriter : FrameWriter
        {
            readonly Process proc;
            readonly Stream stdin;
            readonly string path;
            readonly System.Text.StringBuilder err = new System.Text.StringBuilder();

            public FfmpegWriter(string exe, string path, int w, int h, int fps)
            {
                this.path = path;
                var psi = new ProcessStartInfo(exe,
                    "-y -loglevel error -f rawvideo -pix_fmt rgba -s " + w + "x" + h + " -r " + fps + " -i - " +
                    "-vf vflip -c:v libx264 -preset medium -crf 18 -pix_fmt yuv420p -movflags +faststart \"" + path + "\"")
                { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true, RedirectStandardOutput = true, CreateNoWindow = true };
                proc = Process.Start(psi);
                proc.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); };
                proc.OutputDataReceived += (s, e) => { };
                proc.BeginErrorReadLine();
                proc.BeginOutputReadLine();
                stdin = proc.StandardInput.BaseStream;
            }

            public override void Add(Texture2D frame)
            {
                var data = frame.GetRawTextureData();
                stdin.Write(data, 0, data.Length);
            }

            public override void Dispose()
            {
                try { stdin.Flush(); stdin.Close(); } catch (System.Exception) { }
                if (!proc.WaitForExit(120000)) { try { proc.Kill(); } catch (System.Exception) { } }
                if (err.Length > 0) UnityEngine.Debug.LogWarning("[Capture] ffmpeg: " + err + " (" + path + ")");
                proc.Dispose();
            }
        }

#if UNITY_EDITOR
        class UnityWriter : FrameWriter
        {
            readonly MediaEncoder enc;
            public UnityWriter(string path, int w, int h, int fps)
            {
                var attr = new VideoTrackAttributes { frameRate = new MediaRational(fps), width = (uint)w, height = (uint)h, includeAlpha = false, bitRateMode = UnityEditor.VideoBitrateMode.High };
                enc = new MediaEncoder(path, attr);
            }
            public override void Add(Texture2D frame) { enc.AddFrame(frame); }
            public override void Dispose() { enc.Dispose(); }
        }
#endif
    }
}
