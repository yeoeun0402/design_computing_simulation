ARI 터치스크린 영상 폴더
========================

이 폴더(Assets/StreamingAssets/ARI_Videos)에 영상 파일을 넣으면 Play 중 터치스크린에 바로 나옵니다.
(Play 중에 넣어도 5초 안에 찾아서 다음 화면부터 재생합니다.)

1) 작품 해설 영상  →  해설 화면(07) 왼쪽 큰 칸
     exhibit_1.webm   1번 촉각 부조 (높은 파도)
     exhibit_2.webm   2번 별이 빛나는 밤
     exhibit_3.webm   3번 대형 벽화
     exhibit_4.webm   4번 모자를 쓴 여인
     exhibit_5.webm   5번 네페르티티 흉상
     exhibit_6.webm   6번 구성 VII
     exhibit_7.webm   7번 미디어 아트 (절규)
   파일이 없으면 작품 이미지가 나옵니다.
   ※ 지금 들어 있는 exhibit_*.webm 은 작품 이미지를 천천히 훑는 "샘플" 영상입니다.
     같은 이름으로 덮어쓰면 바뀝니다. (5번은 일부러 비워 두어 이미지가 나오는 것을 확인할 수 있게 함)

2) 수어 영상  →  모든 화면 오른쪽 같은 위치의 칸
     sign/default.webm        모든 화면 공통 (아래 개별 파일이 없을 때)
     sign/explain_2.webm      2번 작품 해설 화면 (explain_<작품번호>)
     sign/welcome.webm        환영 · 출발
     sign/gather.webm         집결 안내
     sign/follow.webm         이동 중 (따라오세요)
     sign/question.webm       질문하기
     sign/tour_end.webm       투어 마무리
     sign/survey_start.webm   설문 시작
     sign/survey_q1.webm ~ sign/survey_q5.webm   설문 문항
     sign/survey_free.webm    자유 의견
     sign/survey_done.webm    설문 완료
     sign/bye.webm            작별 인사
     sign/caution.webm        주의 · 긴급 화면

영상 형식
   .webm (VP8) 을 권장합니다. Linux 의 Unity 는 .mp4(H.264)를 재생하지 못하는 경우가 많습니다.
   .mp4 .mov .m4v .ogv 도 같은 이름이면 찾지만, Linux 에서 안 나오면 아래처럼 바꿔 주세요.
     ffmpeg -i 원본.mp4 -c:v libvpx -b:v 1M -c:a libvorbis exhibit_2.webm
   세로 영상(예: 480x720)이 해설 화면 왼쪽 칸에 가장 잘 맞습니다. 다른 비율은 칸에 맞게 가운데를 잘라 보여 줍니다.
   영상 소리는 지금은 끄고 재생합니다 (아리 음성과 겹치지 않게).
