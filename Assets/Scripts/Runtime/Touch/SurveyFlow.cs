// ARI Unity Lab - SurveyFlow: 투어 마무리 → 만족도 설문 → 작별 (와이어프레임 09~14)
//   09 투어 마무리 [설문하기][건너뛰기] → 10 설문 시작 [시작][다음에 할게요] → 11 문항 1~5 (얼굴 5단계, 이전/다음)
//   → 12 자유 의견 (말로 남기기 / 건너뛰기 / 보내기) → 13 완료 "응답 N / M명" [다음 분 설문하기] → … → 14 안녕히 가세요
//   시뮬레이션: 설문할 참가자(TourGroup)가 한 명씩 화면 앞으로 와서 답을 고른다 (무작위, 조금씩 시간을 두고).
//   사용자가 HUD 터치스크린 패널을 클릭하거나 Enter 를 누르면 그 입력이 바로 반영되고, 6 초 동안 자동 응답을 멈춘다.
//   완료된 응답은 프로젝트 폴더 SurveyResults/ARI_survey_results.csv 에 한 줄씩 쌓인다.
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ARILab
{
    public class SurveyFlow
    {
        public static readonly string[] Questions =
        {
            "투어에 전반적으로 만족하셨나요?",
            "아리의 설명은 이해하기 쉬웠나요?",
            "아리를 따라 이동하는 동안 편안하고 안전했나요?",
            "화면의 자막과 수어 안내가 도움이 되었나요?",
            "다른 분께 아리 도슨트를 추천하시겠어요?",
        };
        public static readonly string[] SatisfyLabels = { "매우 불만족", "불만족", "보통", "만족", "매우 만족" };
        public static readonly string[] AgreeLabels = { "전혀 아니다", "아니다", "보통", "그렇다", "매우 그렇다" };
        static readonly string[] Comments =
        {
            "설명이 쉬워서 아이와 함께 듣기 좋았어요.",
            "자막이 같이 나와서 편했어요.",
            "이동할 때 조금만 더 천천히 가면 좋겠어요.",
            "작품 앞이 붐빌 때 다른 작품부터 보여 줘서 좋았어요.",
            "질문에 바로 답해 줘서 신기했어요.",
            "다음에도 또 참여하고 싶어요.",
        };
        public static string[] LabelsFor(int q) { return q == 0 ? SatisfyLabels : AgreeLabels; }
        public static int Total { get { return Questions.Length + 1; } }

        enum S { TourEnd, Start, Question, Free, Done, Bye, Finished }

        readonly RobotController robot;
        readonly TourGroup group;
        readonly RobotVoice voice;
        readonly List<Exhibit> tour;
        readonly HashSet<Exhibit> skipped;
        readonly System.Random rng = new System.Random();
        S s;
        int want, done, q;
        readonly int[] ans = new int[5];
        string free = "", target = "";
        bool typing;
        float t, wait, userHold, typeAcc;
        string respondent = "";

        public bool Finished { get { return s == S.Finished; } }
        public string Status { get; private set; }
        public int Done { get { return done; } }
        public int Want { get { return want; } }

        public SurveyFlow(RobotController robot, TourGroup group, RobotVoice voice, List<Exhibit> tour, HashSet<Exhibit> skipped)
        {
            this.robot = robot; this.group = group; this.voice = voice; this.tour = tour; this.skipped = skipped;
            Status = "";
        }

        ScreenDisplay Screen { get { return robot != null ? robot.screen : null; } }
        void Show(TouchPage p) { if (Screen != null) Screen.ShowPage(p); }

        public void Begin(int wantCount)
        {
            want = Mathf.Max(0, wantCount); done = 0;
            Go(S.TourEnd);
            if (want > 0 && group != null) group.StartTouch(want, robot.transform, 9999f, "만족도 설문", true, true);   // 사람이 있는 쪽에서 다가감 (로봇이 그쪽으로 돎)
            if (voice != null) voice.Say(RobotVoice.EndText, RobotVoice.EndClip, 0f);
        }

        void Go(S next)
        {
            s = next; t = 0f; wait = Rnd(1.0f, 1.8f);
            switch (s)
            {
                case S.TourEnd: Show(TouchPage.TourEnd(tour, skipped)); break;
                case S.Start:
                    q = 0; free = ""; typing = false; target = "";
                    for (int i = 0; i < ans.Length; i++) ans[i] = -1;
                    respondent = group != null && !string.IsNullOrEmpty(group.ToucherName) ? group.ToucherName : "관람객";
                    Show(TouchPage.SurveyStart());
                    break;
                case S.Question: ShowQuestion(); break;
                case S.Free: Show(TouchPage.SurveyFree(Total, free, typing)); break;
                case S.Done:
                    done++;
                    Save();
                    Show(TouchPage.SurveyDone(done, want, done < want));
                    if (group != null) group.FinishTouch();
                    break;
                case S.Bye:
                    if (group != null) group.CancelTouch();
                    Show(TouchPage.Bye());
                    if (voice != null) voice.Say(RobotVoice.ByeText, RobotVoice.ByeClip, 0f);
                    break;
            }
        }

        void ShowQuestion() { Show(TouchPage.SurveyQuestion(q, Total, Questions[q], LabelsFor(q), ans[q])); }

        /// <summary>매 프레임. action = 화면 버튼 (없으면 null). 끝나면 true</summary>
        public bool Tick(float dt, string action)
        {
            if (s == S.Finished) return true;
            t += dt;
            if (!string.IsNullOrEmpty(action)) { userHold = 6f; Handle(action); }
            else if (userHold > 0f) userHold -= dt;
            else Auto(dt);
            if (typing) TypeStep(dt);
            Status = StatusText();
            return s == S.Finished;
        }

        bool PersonHere { get { return group != null && group.ToucherAtScreen; } }

        /// <summary>참가자 시뮬레이션: 화면 앞에 온 사람이 조금씩 생각한 뒤 누름</summary>
        void Auto(float dt)
        {
            switch (s)
            {
                case S.TourEnd:
                    if (want == 0) { if (t > 7f) Handle("skip"); }
                    else if (PersonHere && t > wait) Handle("survey");
                    else if (t > 45f) Handle("skip");
                    break;
                case S.Start: if (t > wait + 0.6f) Handle("start"); break;
                case S.Question:
                    if (ans[q] < 0 && t > wait) Handle("r" + PickRating());
                    else if (ans[q] >= 0 && t > wait + 0.9f) Handle("next");
                    break;
                case S.Free:
                    if (!typing && string.IsNullOrEmpty(free) && t > wait)
                    {
                        if (rng.NextDouble() < 0.45) { target = Comments[rng.Next(Comments.Length)]; typing = true; typeAcc = 0f; }
                        else Handle("skipfree");
                    }
                    else if (!typing && !string.IsNullOrEmpty(free) && t > wait) Handle("send");
                    break;
                case S.Done:
                    if (done < want) { if (PersonHere && t > 1.5f) Handle("nextperson"); else if (t > 40f) Handle("finish"); }
                    else if (t > 2.5f) Handle("finish");
                    break;
                case S.Bye:
                    if (t > 2f && (voice == null || !voice.Speaking || t > 8f)) s = S.Finished;
                    break;
            }
        }

        void Handle(string a)
        {
            switch (s)
            {
                case S.TourEnd:
                    if (a == "survey" || a == "primary") Go(S.Start);
                    else if (a == "skip") Go(S.Bye);
                    break;
                case S.Start:
                    if (a == "start" || a == "primary") Go(S.Question);
                    else if (a == "later")
                    {
                        if (group != null) group.FinishTouch();
                        want = Mathf.Max(done, want - 1);
                        if (done < want) Go(S.TourEnd); else Go(S.Bye);
                    }
                    break;
                case S.Question:
                    if (a.Length == 2 && a[0] == 'r' && char.IsDigit(a[1])) { ans[q] = a[1] - '0'; t = 0f; wait = Rnd(0.2f, 0.5f); ShowQuestion(); }
                    else if ((a == "next" || a == "primary") && ans[q] >= 0) { q++; if (q >= Questions.Length) Go(S.Free); else { t = 0f; wait = Rnd(1.2f, 2.4f); ShowQuestion(); } }
                    else if (a == "prev") { if (q == 0) Go(S.Start); else { q--; t = 0f; wait = Rnd(1f, 2f); ShowQuestion(); } }
                    break;
                case S.Free:
                    if (a == "speak") { target = Comments[rng.Next(Comments.Length)]; free = ""; typing = true; typeAcc = 0f; Show(TouchPage.SurveyFree(Total, free, true)); }
                    else if (a == "send" || a == "primary" || a == "skipfree") { if (a == "skipfree") free = ""; typing = false; Go(S.Done); }
                    break;
                case S.Done:
                    if (a == "nextperson" || (a == "primary" && done < want)) Go(S.Start);
                    else if (a == "finish" || a == "primary") Go(S.Bye);
                    break;
                case S.Bye:
                    if (a == "primary") s = S.Finished;
                    break;
            }
        }

        void TypeStep(float dt)
        {
            if (s != S.Free) { typing = false; return; }
            typeAcc += dt * 9f;
            int n = Mathf.Min(target.Length, free.Length + (int)typeAcc);
            if (n > free.Length)
            {
                typeAcc -= n - free.Length;
                free = target.Substring(0, n);
                bool more = free.Length < target.Length;
                if (!more) { typing = false; t = 0f; wait = Rnd(0.8f, 1.4f); }
                Show(TouchPage.SurveyFree(Total, free, more));
            }
        }

        int PickRating()
        {
            double r = rng.NextDouble();
            return r < 0.03 ? 0 : r < 0.10 ? 1 : r < 0.30 ? 2 : r < 0.70 ? 3 : 4;
        }

        float Rnd(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }

        string StatusText()
        {
            string who = PersonHere ? " · 화면 앞: " + group.ToucherName : "";
            switch (s)
            {
                case S.TourEnd: return "투어 마무리 화면 — 설문 " + want + "명 예정" + (want > 0 && !PersonHere ? " (참가자가 화면 앞으로 오는 중)" : "") + who;
                case S.Start: return "설문 시작 화면" + who;
                case S.Question: return "설문 " + (q + 1) + " / " + Total + " — " + Questions[q] + (ans[q] >= 0 ? "  → " + LabelsFor(q)[ans[q]] : "") + who;
                case S.Free: return "설문 " + Total + " / " + Total + " 자유 의견" + (typing ? " (입력 중)" : "") + who;
                case S.Done: return "설문 완료 " + done + " / " + want + "명" + (done < want ? " — 다음 분을 기다림" : "");
                case S.Bye: return "작별 인사";
                default: return "";
            }
        }

        // ---- 결과 저장 (CSV, UTF-8)
        void Save()
        {
            try
            {
                string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "SurveyResults"));
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "ARI_survey_results.csv");
                bool head = !File.Exists(file);
                var sb = new System.Text.StringBuilder();
                if (head) sb.AppendLine("시각,로봇,응답자,Q1 전반 만족,Q2 설명 이해,Q3 이동 안전,Q4 자막·수어,Q5 추천,의견");
                sb.Append(System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append(',').Append(robot != null ? robot.robotName : "").Append(',').Append(Csv(respondent));
                for (int i = 0; i < ans.Length; i++) sb.Append(',').Append(ans[i] >= 0 ? (ans[i] + 1).ToString() : "");
                sb.Append(',').Append(Csv(free)).AppendLine();
                File.AppendAllText(file, sb.ToString(), new System.Text.UTF8Encoding(head));
                Debug.Log("[Survey] 응답 저장 (" + done + "/" + want + ") → " + file);
            }
            catch (System.Exception e) { Debug.LogWarning("[Survey] 결과 저장 실패: " + e.Message); }
        }

        static string Csv(string v)
        {
            if (string.IsNullOrEmpty(v)) return "";
            return v.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
        }
    }
}
