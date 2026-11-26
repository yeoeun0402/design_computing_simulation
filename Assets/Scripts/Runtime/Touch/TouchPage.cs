// ARI Unity Lab - TouchPage: 터치스크린 한 화면의 내용 (와이어프레임 01~19)
//   (2026-11-19) 그리는 모양은 새 디자인 시안(유리 카드)으로 바뀜 — 화면 내용·버튼 id 는 그대로.
//   TouchUI 가 kind 에 맞는 배치로 그린다. DocentTour 등은 아래 정적 함수로 화면을 만들어 ScreenDisplay.ShowPage 에 넘긴다.
//     01 Standby 대기·충전   02 Moving 혼자 이동   03 Gather 집결   04 Welcome 환영·출발   (05 설정 = 버튼으로 여는 창)
//     06 FollowMe 이동 중    07 Explain 작품 해설   08 Question 질문하기   09 TourEnd 투어 마무리
//     10 SurveyStart  11 SurveyQuestion  12 SurveyFree  13 SurveyDone  14 Bye
//     15 CautionMakeWay  16 CautionPause  17 CautionCrowd  18 CautionBattery  19 Emergency (주황 / 빨강 화면)
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public enum TouchPageKind
    {
        Generic, Standby, Moving, Gather, Welcome, FollowMe, Explain, Question, TourEnd,
        SurveyStart, SurveyQuestion, SurveyFree, SurveyDone, Bye,
        CautionMakeWay, CautionPause, CautionCrowd, CautionBattery, Emergency
    }

    public class TouchPage
    {
        public TouchPageKind kind = TouchPageKind.Generic;
        public string center = "";          // 헤더 가운데
        public string right;                // 헤더 오른쪽 (null = 자동: 자막·수어 상태 / 배터리)
        public string title = "", sub = "", note = "", caption = "";
        public string primary = "", secondary = "";
        public string primaryId = "primary", secondaryId = "secondary";
        public bool sign = true;            // 오른쪽 수어 영상 칸
        public bool captionBar = true;      // 아래 자막 바 (꺼지면 얇은 안내 줄)
        public string signKey = "";         // 수어 영상 파일 이름 (sign/<key>)

        // ---- 화면별 데이터
        public Exhibit exhibit;             // 해설 · 이동 · 혼잡
        public int index, total;            // 해설 i / N, 이동 다음 작품 i / N
        public List<Exhibit> tour;          // 방문 순서 (이동 진행 점 · 마무리 썸네일)
        public List<Vector3> route;         // 이동 경로 (미니맵)
        public int count, needed, registered;
        public string destination = "";
        public int routeStage = -1;         // 02: 0 Station 1 셔터 2 Storage 3 Main
        public string[] chips;
        public string clock = "";
        // 질문
        public bool listening;
        public string heard = "", answer = "";
        // 설문
        public int qIndex, qTotal = 6, selected = -1;
        public string[] labels;
        public string freeText = "";
        public bool typing;
        public int doneCount, wantCount;
        public HashSet<Exhibit> skipped;

        public bool IsWarning { get { return kind >= TouchPageKind.CautionMakeWay; } }

        // ============================================================ 만들기
        public static TouchPage Generic(string title, string body, string button = "", string center = "")
        {
            return new TouchPage { kind = TouchPageKind.Generic, title = title ?? "", sub = body ?? "", primary = button ?? "", center = center ?? "", caption = "" };
        }

        public static TouchPage Standby(string clock, string note = "투어 참가자는 라운지 집결 구역으로 모여 주세요", string center = "대기 · 충전 중")
        {
            return new TouchPage { kind = TouchPageKind.Standby, center = center, title = "안녕하세요! 도슨트 로봇 아리입니다", clock = clock, sub = "투어 신청은 안내데스크에서 해 주세요", note = note, sign = false, captionBar = false, signKey = "standby" };
        }

        public static TouchPage Moving(string destination, int stage, string note = "길을 조금만 비켜 주세요", string title = "이동 중입니다")
        {
            return new TouchPage { kind = TouchPageKind.Moving, center = "이동 중", title = title, destination = destination, routeStage = stage, note = note, sign = false, captionBar = false };
        }

        public static TouchPage Gather(int count, int needed, int registered)
        {
            return new TouchPage
            {
                kind = TouchPageKind.Gather, center = "투어 집결", title = "도슨트 투어 집결", sub = "라운지 표시 구역에 모여 주세요",
                count = count, needed = needed, registered = registered,
                note = "신청 " + registered + "명이 모두 모이면 출발합니다",
                caption = "도슨트 투어 참가자분들은 이쪽 표시 구역으로 모여 주세요.", signKey = "gather"
            };
        }

        public static TouchPage Welcome(int people, int exhibits, int minutes, string caption)
        {
            return new TouchPage
            {
                kind = TouchPageKind.Welcome, center = "투어 시작", title = "환영합니다!",
                sub = people + "명 확인했어요. 도슨트 아리와 함께 작품 " + exhibits + "점을 둘러봐요.",
                chips = new[] { "작품 " + exhibits + "점", "예상 소요 " + minutes + "분" },
                primary = "출발", primaryId = "depart", secondary = "자막 · 수어 · 음성 설정", secondaryId = "settings",
                caption = caption, signKey = "welcome"
            };
        }

        public static TouchPage FollowMe(Exhibit next, int index, int total, List<Exhibit> tour, List<Vector3> route, string caption = "다음 작품으로 이동하겠습니다. 저를 따라와 주세요.")
        {
            return new TouchPage
            {
                kind = TouchPageKind.FollowMe, center = next != null ? "이동 · 다음 작품 " + index + " / " + total : "이동 · 출구로",
                exhibit = next, index = index, total = total, tour = tour, route = route,
                title = next != null ? next.order + ". " + next.titleKo : "출구 배웅",
                sub = next != null ? next.artist + (string.IsNullOrEmpty(next.year) ? "" : " · " + next.year) : "오늘 투어를 마치고 출구까지 안내해 드릴게요",
                note = "천천히 따라와 주세요", caption = caption, signKey = "follow"
            };
        }

        public static TouchPage Explain(Exhibit ex, int index, int total, string caption)
        {
            var c = ExhibitContent.Get(ex);
            return new TouchPage
            {
                kind = TouchPageKind.Explain, center = "해설 " + index + " / " + total, exhibit = ex, index = index, total = total,
                title = ex != null ? ex.titleKo : "", sub = c.summary,
                note = ex != null ? Join(" · ", ex.artist, ex.year, c.material) : "",
                primary = "질문하기", primaryId = "question", secondary = "다시 듣기", secondaryId = "replay",
                caption = caption, signKey = ex != null ? "explain_" + ex.order : ""
            };
        }

        public static TouchPage Question(Exhibit ex, int index, int total, bool listening, string heard, string answer)
        {
            return new TouchPage
            {
                kind = TouchPageKind.Question, center = "해설 " + index + " / " + total + " · 질문", exhibit = ex, index = index, total = total,
                title = "질문을 말씀해 주세요", listening = listening, heard = heard ?? "", answer = answer ?? "",
                primary = "해설로 돌아가기", primaryId = "back",
                caption = !string.IsNullOrEmpty(answer) ? answer : !string.IsNullOrEmpty(heard) ? heard : "질문을 말씀해 주세요.", signKey = "question"
            };
        }

        public static TouchPage TourEnd(List<Exhibit> tour, HashSet<Exhibit> skipped)
        {
            int seen = 0; foreach (var e in tour) if (skipped == null || !skipped.Contains(e)) seen++;
            return new TouchPage
            {
                kind = TouchPageKind.TourEnd, center = "투어 마무리", title = "관람해 주셔서 감사합니다", sub = "오늘 함께 본 작품 " + seen + "점",
                tour = tour, skipped = skipped, note = "만족도 설문에 참여해 주세요 · 1분이면 끝나요",
                primary = "설문하기", primaryId = "survey", secondary = "건너뛰기", secondaryId = "skip",
                caption = RobotVoice.EndText, signKey = "tour_end"
            };
        }

        public static TouchPage SurveyStart()
        {
            return new TouchPage
            {
                kind = TouchPageKind.SurveyStart, center = "만족도 설문", title = "만족도 설문",
                chips = new[] { "1분이면 끝나요", SurveyFlow.Questions.Length + 1 + "문항", "이름을 묻지 않아요" },
                sub = "답변은 아리 도슨트를 더 좋게 만드는 데만 사용됩니다.",
                primary = "시작", primaryId = "start", secondary = "다음에 할게요", secondaryId = "later",
                caption = "간단한 설문에 참여해 주시겠어요? 1분이면 끝나요.", signKey = "survey_start"
            };
        }

        public static TouchPage SurveyQuestion(int q, int total, string question, string[] labels, int selected)
        {
            return new TouchPage
            {
                kind = TouchPageKind.SurveyQuestion, center = "설문 " + (q + 1) + " / " + total, qIndex = q, qTotal = total, title = question, labels = labels, selected = selected,
                primary = "다음", primaryId = "next", secondary = "이전", secondaryId = "prev", caption = question, signKey = "survey_q" + (q + 1)
            };
        }

        public static TouchPage SurveyFree(int total, string text, bool typing)
        {
            return new TouchPage
            {
                kind = TouchPageKind.SurveyFree, center = "설문 " + total + " / " + total + " · 선택", qIndex = total - 1, qTotal = total,
                title = "더 하고 싶은 말이 있나요?", freeText = text ?? "", typing = typing,
                primary = "보내기", primaryId = "send", secondary = "건너뛰기", secondaryId = "skipfree",
                caption = "마지막으로 하고 싶은 말이 있으면 남겨 주세요. 건너뛰어도 괜찮아요.", signKey = "survey_free"
            };
        }

        public static TouchPage SurveyDone(int done, int want, bool more)
        {
            return new TouchPage
            {
                kind = TouchPageKind.SurveyDone, center = "설문 완료", title = "참여해 주셔서 감사합니다", sub = "응답 " + done + " / " + want + "명 완료",
                doneCount = done, wantCount = want, primary = more ? "다음 분 설문하기" : "마치기", primaryId = more ? "nextperson" : "finish",
                caption = more ? "설문에 참여해 주셔서 감사합니다. 다음 분도 참여해 주세요." : "설문에 참여해 주셔서 감사합니다.", signKey = "survey_done"
            };
        }

        public static TouchPage Bye()
        {
            return new TouchPage { kind = TouchPageKind.Bye, center = "투어 종료", title = "안녕히 가세요!", sub = "즐거운 관람 되세요", caption = RobotVoice.ByeText, signKey = "bye" };
        }

        public static TouchPage Caution(TouchPageKind k, string title, string sub, string caption, string center = "주의", string right = "LED 주황")
        {
            return new TouchPage { kind = k, center = center, right = right, title = title, sub = sub, caption = caption, signKey = "caution" };
        }

        public static TouchPage MakeWay(string title = "아리가 지나갈 수 있게\n비켜주세요", string sub = "길을 조금만 비켜 주시면 지나갈게요", string caption = null)
        {
            return Caution(TouchPageKind.CautionMakeWay, title, sub, caption ?? RobotVoice.MakeWayText + ".");
        }

        public static TouchPage Pause(string sub = "로봇과 너무 가까워요. 한 걸음 물러나 주세요", string title = "잠시 멈춥니다")
        {
            return Caution(TouchPageKind.CautionPause, title, sub, sub + ".");
        }

        public static TouchPage Crowd(Exhibit next)
        {
            var p = Caution(TouchPageKind.CautionCrowd, "작품 앞이 붐벼요", "다른 작품을 먼저 안내할게요", "작품 앞이 붐비네요. 다른 작품을 먼저 보고 다시 올게요.", "주의 · 혼잡");
            p.exhibit = next;
            return p;
        }

        public static TouchPage Battery(float battery)
        {
            return Caution(TouchPageKind.CautionBattery, "충전하러 돌아갑니다", "다른 아리가 이어서 안내해요. 잠시만 기다려 주세요",
                           "배터리가 부족해 충전하러 돌아갑니다. 다른 아리가 이어서 안내해 드릴게요.", "주의 · 배터리 부족", "배터리 " + battery.ToString("F0") + "%");
        }

        public static TouchPage Emergency(string sub = "직원을 호출했습니다. 잠시만 기다려 주세요", string caption = "긴급 정지했습니다. 직원을 호출했으니 잠시만 기다려 주세요.")
        {
            return Caution(TouchPageKind.Emergency, "긴급 정지", sub, caption, "긴급 정지", "LED 빨강 깜빡임");
        }

        static string Join(string sep, params string[] parts)
        {
            var l = new List<string>();
            foreach (var s in parts) if (!string.IsNullOrEmpty(s)) l.Add(s);
            return string.Join(sep, l.ToArray());
        }
    }
}
