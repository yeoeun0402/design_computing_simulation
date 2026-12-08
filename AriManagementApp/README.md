# 데스크탑에서 아리 시연 이어가기

Unity Hub에서 저장소 폴더를 추가하고 Unity `6000.6.7f1`로 `Assets/Scenes/ARI_Exhibition.unity`를 엽니다. 로봇 스테이션 배치와 충전기·작업대의 Unity용 에셋이 포함돼 있습니다.

## 아리 조종 앱 실행

저장소의 `AriManagementApp` 폴더에서 아래 명령을 실행합니다.

```powershell
python -m pip install -r requirements.txt
python setup_unity.py
python server.py
```

1. Unity에서 `ARI_Exhibition` 씬을 열고 **Play**를 누릅니다.
2. 같은 PC 브라우저에서 [아리 조종](http://127.0.0.1:8765/control.html)을 엽니다. **Unity 연결됨**이 표시되면 `ARI_1`, `ARI_2`를 선택해 조종할 수 있습니다.
3. 아리 가슴 화면을 태블릿에 띄울 때는 같은 Wi-Fi에서 Unity 콘솔의 `[태블릿]` 주소를 엽니다. 이 화면 서버의 기본 포트는 `8090`입니다.

`setup_unity.py`는 이 PC 전용 토큰과 Unity 접속 파일을 생성합니다. 기존에 다른 설정이 있으면 현재 파일을 보존합니다. 전시 등록 데이터와 업로드한 작품 미디어는 로컬 `ari-data` 폴더에 저장됩니다. 서버의 기본 주소는 이 PC 안에서만 접속됩니다.

## 전체 탑뷰

Play 중 Game 탭에서 **전시장 탑뷰**를 누릅니다. `+`와 `−` 버튼으로 확대·축소하고 **전체 보기**로 돌아갈 수 있습니다. 최신 발표용 PNG에는 도크에서 집결지점까지 분홍색 선과 하늘색 관람 동선이 표시됩니다. [1920×1080 탑뷰](../Captures/DCS_TopView_20261206/topview_exhibition_pink_approach.png)
