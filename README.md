# 아리 관리 앱

전시 운영과 Unity에서 시뮬레이션하는 아리의 조종에 쓰는 로컬 웹 앱입니다.

## 앱 실행

저장소 루트에서 실행합니다.

```powershell
python -m pip install -r requirements.txt
python server.py
```

같은 PC에서 [전시 운영](http://127.0.0.1:8765/)이나 [아리 조종](http://127.0.0.1:8765/control.html)을 엽니다. 전시 데이터와 작품 미디어는 로컬 `ari-data/`에 저장됩니다.

## Unity 연결

Unity 프로젝트는 [데스크탑 인수인계 브랜치](https://github.com/yeoeun0402/design_computing_simulation/tree/codex/ari-desktop-handoff)에서 받습니다. 이 앱 브랜치의 저장소 루트에서 아래 경로를 실제 Unity 프로젝트 폴더로 바꿔 실행합니다.

```powershell
python setup_unity.py --unity-project 'C:\UnityProjects\ARI-GitHub'
```

설정 스크립트는 앱 폴더에 이 PC 전용 토큰을 만들고 Unity의 `UserSettings`에 연결 정보를 기록합니다. 기존 연결 설정이 다르면 파일을 보존하고 그 경로를 표시합니다. 서버를 실행한 상태에서 Unity `6000.6.7f1`로 `Assets/Scenes/ARI_Exhibition.unity`를 열고 **Play**를 누릅니다. 아리 조종 화면에서 **Unity 연결됨**이 표시되면 `ARI_1` 또는 `ARI_2`를 선택합니다.
