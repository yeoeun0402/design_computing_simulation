// DCS - 촬영 보관함 창 · 메뉴 (2026-11-26)
//   메뉴 DCS ▸ 촬영 ▸ 촬영 보관함         날짜별 사진·영상 목록, 개수·용량, 열기 / 폴더에서 보기
//         DCS ▸ 촬영 ▸ 사진 찍기 (F11)     Play 중에만
//         DCS ▸ 촬영 ▸ 영상 녹화 시작·끝 (F12)
//         DCS ▸ 촬영 ▸ 저장 폴더 열기 · 촬영 기록(csv) 열기
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DCS.Capture.EditorTools
{
    public sealed class SimCaptureWindow : EditorWindow
    {
        [MenuItem("DCS/촬영/촬영 보관함", false, 100)]
        static void Open() { GetWindow<SimCaptureWindow>("촬영 보관함").Refresh(); }

        [MenuItem("DCS/촬영/사진 찍기 (F11)", false, 111)]
        static void Photo() { if (SimCapture.Instance != null) SimCapture.Instance.TakePhoto(); }
        [MenuItem("DCS/촬영/사진 찍기 (F11)", true)]
        static bool PhotoOk() { return EditorApplication.isPlaying && SimCapture.Instance != null; }

        [MenuItem("DCS/촬영/영상 녹화 시작·끝 (F12)", false, 112)]
        static void Video() { if (SimCapture.Instance != null) SimCapture.Instance.ToggleVideo(); }
        [MenuItem("DCS/촬영/영상 녹화 시작·끝 (F12)", true)]
        static bool VideoOk() { return EditorApplication.isPlaying && SimCapture.Instance != null; }

        [MenuItem("DCS/촬영/저장 폴더 열기", false, 130)]
        static void OpenFolder() { SimCapture.EnsureReadme(); EditorUtility.OpenWithDefaultApp(SimCapture.Root); }

        [MenuItem("DCS/촬영/촬영 기록(csv) 열기", false, 131)]
        static void OpenLog()
        {
            if (File.Exists(SimCapture.LogPath)) EditorUtility.OpenWithDefaultApp(SimCapture.LogPath);
            else Debug.Log("[SimCapture] 아직 촬영 기록이 없습니다: " + SimCapture.LogPath);
        }

        class Item { public string path, name, kind; public long bytes; public DateTime time; }
        class Day { public string date; public List<Item> items = new List<Item>(); public bool open; }
        readonly List<Day> days = new List<Day>();
        Vector2 scroll;
        long totalBytes; int photos, videos;
        double nextRefresh;

        void OnEnable() { Refresh(); }
        void OnFocus() { Refresh(); }

        void Update()
        {
            // Play 중 새로 찍힌 파일이 보이도록 가끔 다시 읽음
            if (EditorApplication.timeSinceStartup > nextRefresh) { nextRefresh = EditorApplication.timeSinceStartup + 3; Refresh(); Repaint(); }
        }

        void Refresh()
        {
            var openDays = new HashSet<string>(days.Where(d => d.open).Select(d => d.date));
            days.Clear(); totalBytes = 0; photos = videos = 0;
            string root = SimCapture.Root;
            var map = new SortedDictionary<string, Day>(Comparer<string>.Create((a, b) => string.CompareOrdinal(b, a)));
            foreach (var (sub, kind) in new[] { ("Photos", "사진"), ("Videos", "영상") })
            {
                string dir = Path.Combine(root, sub);
                if (!Directory.Exists(dir)) continue;
                foreach (var dayDir in Directory.GetDirectories(dir))
                {
                    string date = Path.GetFileName(dayDir);
                    if (!map.TryGetValue(date, out var day)) map[date] = day = new Day { date = date, open = openDays.Contains(date) };
                    foreach (var f in Directory.GetFiles(dayDir))
                    {
                        var fi = new FileInfo(f);
                        if (fi.Name.StartsWith(".")) continue;
                        day.items.Add(new Item { path = f, name = fi.Name, kind = kind, bytes = fi.Length, time = fi.LastWriteTime });
                        totalBytes += fi.Length;
                        if (kind == "사진") photos++; else videos++;
                    }
                }
            }
            foreach (var d in map.Values) { d.items.Sort((a, b) => b.time.CompareTo(a.time)); days.Add(d); }
            if (days.Count > 0 && openDays.Count == 0) days[0].open = true;
        }

        void OnGUI()
        {
            EditorGUILayout.LabelField("DCS 시뮬레이션 촬영 보관함", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Play 중 Game 창을 클릭한 뒤  F11 = 사진 · Shift+F11 = 고해상도 사진 · F12 = 영상 녹화 시작/끝\n" +
                                    "저장 위치: " + SimCapture.Root, MessageType.None);
            var cap = SimCapture.Instance;
            if (cap != null && cap.Recording)
                EditorGUILayout.HelpBox("● 녹화 중  " + TimeSpan.FromSeconds(cap.RecordedSeconds).ToString(@"mm\:ss") + "   (F12 로 끝)", MessageType.Warning);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("사진 " + photos + " · 영상 " + videos + " · 전체 " + Size(totalBytes));
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("새로 고침", GUILayout.Width(80))) Refresh();
                if (GUILayout.Button("폴더 열기", GUILayout.Width(80))) OpenFolder();
                if (GUILayout.Button("기록 csv", GUILayout.Width(80))) OpenLog();
            }
            using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || cap == null))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("사진 찍기 (F11)")) cap.TakePhoto();
                if (GUILayout.Button(cap != null && cap.Recording ? "녹화 끝 (F12)" : "녹화 시작 (F12)")) cap.ToggleVideo();
            }
            EditorGUILayout.Space();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (days.Count == 0) EditorGUILayout.LabelField("아직 촬영한 파일이 없습니다.");
            foreach (var d in days)
            {
                long sz = d.items.Sum(i => i.bytes);
                d.open = EditorGUILayout.Foldout(d.open, d.date + "   (" + d.items.Count + "개, " + Size(sz) + ")", true);
                if (!d.open) continue;
                foreach (var it in d.items)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label(it.kind, GUILayout.Width(32));
                        GUILayout.Label(it.time.ToString("HH:mm:ss"), GUILayout.Width(60));
                        GUILayout.Label(it.name, GUILayout.MinWidth(120));
                        GUILayout.Label(Size(it.bytes), GUILayout.Width(70));
                        if (GUILayout.Button("열기", GUILayout.Width(44))) EditorUtility.OpenWithDefaultApp(it.path);
                        if (GUILayout.Button("위치", GUILayout.Width(44))) EditorUtility.RevealInFinder(it.path);
                    }
                }
            }
            EditorGUILayout.EndScrollView();
        }

        static string Size(long b)
        {
            if (b >= 1L << 30) return (b / (double)(1L << 30)).ToString("F2") + " GB";
            if (b >= 1L << 20) return (b / (double)(1L << 20)).ToString("F1") + " MB";
            return (b / 1024.0).ToString("F0") + " KB";
        }
    }
}
