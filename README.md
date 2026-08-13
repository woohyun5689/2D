# Han River RPG - Unity 6 Pixel Prototype

## 기본 데모 배치 상태

- `KoreanTownDemo`의 길 Tilemap은 빈 상태로 시작합니다. Grid, Tilemap, TilemapRenderer, TilemapCollider2D와 길 블록 에셋은 유지되므로 에디터에서 직접 길을 그릴 수 있습니다.
- 데모 씬에는 기본 몬스터가 배치되지 않습니다. 몬스터 스크립트와 연습용 몬스터 에셋은 프로젝트에 그대로 남아 있어 필요할 때 직접 배치할 수 있습니다.
- `Build or Refresh Demo`를 실행해도 기본 길이나 몬스터를 새로 만들지 않습니다. 이미 저장한 사용자 배치는 씬별 배치 저장본에서 복구됩니다.

Unity `6000.3.15f1`용으로 만든 한국 배경의 캐주얼 2D 횡스크롤 RPG 프로토타입입니다.

## 바로 실행하기

1. Unity Hub에서 이 폴더를 Unity `6000.3.15f1`로 엽니다.
2. `Assets/Game/Scenes/KoreanTownDemo.unity` 씬을 엽니다.
3. Play 버튼을 누릅니다.

처음부터 다시 생성해야 하면 Unity 메뉴에서 `Tools > Han River RPG > Build or Refresh Demo`를 실행합니다. 이미 만든 Map/Character/Skill 데이터 에셋의 수정값은 덮어쓰지 않습니다.

## 기본 조작

| 동작 | 기본 키 |
|---|---|
| 이동 | 방향키 |
| 점프 | Left Alt |
| 평타 | Left Control |
| 스킬 1 | Left Shift |
| 스킬 2~8 | 숫자 1~7 |
| 키 설정 열기 | F10 또는 HUD의 `키 설정` 버튼 |

키 설정 화면에서 바꿀 동작을 누른 다음 원하는 키를 누르면 됩니다. 이미 사용 중인 키를 고르면 두 동작의 키가 자동으로 서로 바뀌며, 설정은 PlayerPrefs에 JSON으로 저장됩니다. F10은 설정 화면 전용 예약 키입니다.

## 맵 배치 HUD로 배경과 오브젝트 넣기

Unity 메뉴에서 `Tools > Han River RPG > Map Placement HUD`를 누르면 전용 편집 창이 열립니다. 단축키는 `Ctrl+Shift+M`입니다.

1. `주 배경`의 Sprite 칸에 Project 이미지를 끌어 놓거나 `외부 이미지 가져오기`로 PNG/JPG를 불러옵니다.
2. `주 배경 적용`을 누르면 씬과 Map 데이터에 함께 저장됩니다.
3. `오브젝트 배치`에 Sprite 또는 Prefab을 끌어 놓습니다.
4. 정렬 순서와 충돌 여부를 고른 뒤 `씬 클릭 배치 시작`을 누릅니다.
5. Scene 창에서 왼쪽 클릭으로 계속 배치하고, `Esc` 또는 오른쪽 클릭으로 종료합니다.

배치 오브젝트는 `Environment - Edit Map Here > User Objects - Edit Here` 아래에 정리됩니다. `씬 + 배치 저장` 버튼이나 `Ctrl+S`를 누르면 별도 레이아웃 Prefab에도 저장됩니다. 배치 오브젝트와 블록 길, 배경 위치·크기·색상은 `Build or Refresh Demo`를 다시 실행해도 유지됩니다. 위치는 맵 Grid 또는 직접 지정한 간격으로 스냅할 수 있으며, 추천 정렬 순서는 뒷장식 `0`, 길 주변 오브젝트 `12`, 전경 `30`입니다.

## 블록으로 길 편집하기

- 씬 Hierarchy: `Environment - Edit Map Here > Block Map - Paint Paths Here > Solid Path Blocks`
- 블록 타일: `Assets/Game/Data/Tiles/KoreanPathBlock.asset`
- Tile Palette 열기: `Tools > Han River RPG > Open Tile Palette`

`Solid Path Blocks` Tilemap을 선택한 뒤 Tile Palette에서 블록을 칠하거나 지우면 길, 계단, 발판을 자유롭게 만들 수 있습니다. 충돌은 `TilemapCollider2D`가 자동으로 담당합니다. `Pixel Korean Spring Town`은 충돌이 전혀 없는 원경 전용 레이어라서 길 편집과 독립되어 있습니다.

## 게임 정보 수정하기

- 맵/한국 지역/배경/스폰: `Assets/Game/Data/Maps/KoreanSpringTown.asset`
- 캐릭터 이름/설명/능력치/이동/점프: `Assets/Game/Data/Characters/NeighborhoodHero.asset`
- 8개 스킬 피해/MP/쿨다운/범위: `Assets/Game/Data/Skills/`
- 도트 배경 폴더: `Assets/Game/Art/Environment/`
- 캐릭터 이미지: 현재 비어 있음(원하는 도트 스프라이트를 나중에 직접 지정 가능)

캐릭터 이름·소개·출신·직업·레벨·능력치는 그대로 유지됩니다. 캐릭터 이미지 슬롯만 비워 두었으며, 나중에 원하는 도트 스프라이트를 직접 넣을 수 있습니다. 맵 스폰과 배경색, 배경 이미지는 `MapRuntimeContext`가 씬 시작 때 반영합니다.

## 개발 도구

- `Tools > Han River RPG > Validate Demo`: 씬, 8개 스킬, 키 설정, 타일 충돌, 배경 분리, Point 필터를 검사합니다.
- `Tools > Han River RPG > Map Placement HUD`: 배경 변경, Sprite/Prefab 클릭 배치, 정렬·충돌·스냅·저장을 한 창에서 처리합니다.
- `Tools > Han River RPG > Capture Demo Preview`: `Logs/DemoPreview.png`에 게임 카메라 미리보기를 저장합니다.
- `Tools > Han River RPG > Reimport Pixel Art`: 도트 이미지를 Point/무압축/밉맵 없음으로 다시 임포트합니다.

## Unity CLI

공식 Unity CLI 베타와 Unity Pipeline 패키지가 적용되어 있습니다. 새 PowerShell 창에서는 `unity --version`으로 설치 상태를 확인할 수 있습니다. 프로젝트용 실행 도우미는 항상 Unity `6000.3.15f1`을 사용합니다.

```powershell
# 프로젝트/씬/스킬 상태 확인
powershell -ExecutionPolicy Bypass -File .\Tools\UnityCli.ps1 status

# 전체 구조 검증
powershell -ExecutionPolicy Bypass -File .\Tools\UnityCli.ps1 validate

# 편집 가능한 데모 씬 재생성 후 검증
powershell -ExecutionPolicy Bypass -File .\Tools\UnityCli.ps1 rebuild

# Logs/DemoPreview.png 생성
powershell -ExecutionPolicy Bypass -File .\Tools\UnityCli.ps1 preview

# 정확한 Editor 버전으로 프로젝트 열기
powershell -ExecutionPolicy Bypass -File .\Tools\UnityCli.ps1 open
```

Unity Editor가 열려 있을 때는 `powershell -ExecutionPolicy Bypass -File .\Tools\UnityCli.ps1 commands`로 Pipeline 명령 목록을 볼 수 있습니다. `pipeline` 동작은 설치된 Pipeline 상태를 JSON으로 보여 줍니다.

현재 프로토타입은 캐릭터 이미지가 없는 상태에서도 점프, 평타, 8개 범위 스킬, MP/쿨다운, 피격/사망, 연습 몬스터, 카메라, HUD, 런타임 키 재배치가 작동합니다. 개별 스킬 전용 VFX/사운드는 각 데이터 에셋의 Effect Prefab/Audio Clip 슬롯으로 확장할 수 있습니다.
