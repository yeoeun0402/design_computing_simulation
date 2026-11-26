# ThirdParty 에셋 출처 · 라이선스 (ARI Unity Lab, 2026-11)

## 명화 이미지 (저작권 보호기간 만료 작품, 퍼블릭 도메인)
| 파일 | 작품 | 사용처 | 받은 곳 |
|---|---|---|---|
| Paintings/VanGogh_StarryNight_1889.jpg | 빈센트 반 고흐, 「별이 빛나는 밤」 1889 | 2. 풍경화 | github.com/jcjohnson/neural-style (examples/inputs) |
| Paintings/Turner_ShipwreckOfTheMinotaur_1810.jpg | J. M. W. 터너, 「미노타우로스호의 난파」 c.1810 | 3. 대형 벽화 | github.com/lengstrom/fast-style-transfer (examples/style) |
| Paintings/Matisse_WomanWithAHat_1905.jpg | 앙리 마티스, 「모자를 쓴 여인」 1905 | 4. 초상화 | github.com/jcjohnson/neural-style |
| Paintings/Kandinsky_CompositionVII_1913.jpg | 바실리 칸딘스키, 「구성 VII」 1913 | 6. 추상화 | github.com/cysmith/neural-style-tf (styles) |
| Paintings/Munch_TheScream_1893.jpg | 에드바르 뭉크, 「절규」 1893 | 7. 미디어 아트 (일렁이는 화면) | github.com/jcjohnson/neural-style |
| Relief/Hokusai_GreatWave_1831.jpg | 가쓰시카 호쿠사이, 「가나가와 해변의 높은 파도」 c.1831 | 1. 촉각 부조 | github.com/lengstrom/fast-style-transfer |

※ 마티스(1954 사망)·칸딘스키(1944 사망)·뭉크(1944 사망)는 한국 저작권법상 보호기간이 끝났고, 미국 기준으로도 1929년 이전 공표작이라 퍼블릭 도메인.

## 3D 모델
| 파일 | 내용 | 라이선스 | 받은 곳 |
|---|---|---|---|
| Sculpture/Nefertiti.fbx (+ BaseColor/Normal) | 「네페르티티 흉상」 복제품 3D 스캔 (Fraunhofer IGD, CultLab3D) | CC BY-NC (비상업적 이용, 출처 표시) | three.js examples/models/gltf/Nefertiti |
| People/Visitor_Xbot.fbx | Mixamo "X Bot" 마네킹 + walk / idle 애니메이션 | Mixamo(Adobe) 이용 약관 — 프로젝트 내 사용 가능, 원본 단독 재배포 금지 | three.js examples/models/gltf/Xbot.glb |
| Relief/TactileRelief_GreatWave.fbx | 호쿠사이 「높은 파도」 명암을 높이(18 mm)로 바꾼 촉각 부조 메쉬 (1.0 x 0.55 m) | 직접 생성 | — |

변환: glb → FBX (Blender 5.2, -Z forward / Y up), 네페르티티는 높이 1 m 로 정규화(씬에서 다시 크기 지정), 사람은 walk·idle 두 동작만 남김.
