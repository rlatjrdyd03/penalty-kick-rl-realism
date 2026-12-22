# A1 경기장: 로컬 작업본

팀 프로젝트: Unity **6000.0.85f2**, ML-Agents **4.0.3**, URP **17.0.4**.
GitHub에는 업로드하지 않은 작업이다. 검증 결과는 프로젝트 폴더의 `LocalVerification/A1-validation.txt`에 생성된다.

2026-11-18 검증 완료: Unity 6000.0.85f2에서 컴파일, 구조 검사, Play 모드 물리 검사,
가상 키보드·마우스를 사용한 카메라 조작 검사, URP 화면 렌더링 및 이미지 확인을 통과했다.
테스트는 같은 Assets/Packages/ProjectSettings를 복사한 별도 로컬 프로젝트에서 실행했다.
팀 저장소에는 검증한 경기장 파일과 Unity가 생성한 .meta를 함께 복사했다.
패키지 버전과 팀의 SampleScene·ProjectSettings는 변경하지 않았다.

## 1. 열고 확인하기

Unity에서 `Assets/PenaltyArena/Scenes/ArenaPreview.unity`를 연다.
직접 추가한 메뉴 `Penalty > A1 > Open Arena Preview`로 열 수도 있다.
`PenaltyArena`는 재사용할 경기장 프리팹이다. `PreviewOnly_NotAgents`, 카메라, 조명은 테스트 장면에만 있다.
공/슈터/키퍼의 학습 코드, 골 판정, 리셋, 규칙 봇은 포함하지 않는다.

| 부분 | 값 |
|---|---|
| 축 | X: 공 진행 방향, Y: 높이, Z: 좌우 |
| 골라인 | X=0 |
| 골대 안쪽 | Z=-3.66~+3.66, Y=0~2.44 |
| 기둥 두께 | 0.12m, 골대 안쪽 크기 바깥에 배치 |
| 공 시작 중심 | (-11, 0.11, 0) |
| 임시 슈터 발밑 기준점 | (-14, 0, 0) |
| 임시 키퍼 발밑 기준점 | (-0.2, 0, 0) |
| 지면 윗면 | Y=0 |

`Anchors`의 빈 오브젝트는 팀 코드가 참조할 기준점이다. 시작 위치 무작위화는 이 프리팹에 구현하지 않았다.
그물과 표시선은 시각용이고 충돌하지 않는다. 지면과 골대 기둥 3개에만 Collider가 있다.
공이 골대를 통과해도 골 판정이 나오는 장면은 아니다. 판정은 진성의 MatchManager와 나중에 연결한다.

## 2. 코드의 작은 조각: 프리팹으로 묶기

`Assets/PenaltyArena/Editor/ArenaBuilder.cs`의 핵심은 다음과 같다.

```csharp
var arena = new GameObject("PenaltyArena").transform;
var field = Child(arena, "Field");
Box(field, "Ground", new Vector3(-7, -.15f, 0), new Vector3(30, .3f, 46), grass);
PrefabUtility.SaveAsPrefabAssetAndConnect(arena.gameObject, PrefabPath, InteractionMode.AutomatedAction);
```

줄별 의미:

1. 바닥·골대·표시선·기준점을 담을 최상위 오브젝트를 만든다.
2. 그 아래에 바닥 그룹을 만든다. `Child`는 부모를 지정하고 로컬 좌표를 초기화하는 보조 함수다.
3. 두께 0.3m인 바닥을 만든다. 중심 높이가 -0.15이므로 바닥 윗면은 정확히 0이다.
4. 전체 계층을 프리팹으로 저장하고 현재 장면의 오브젝트도 그 프리팹의 인스턴스로 연결한다.

확인 방법: Hierarchy의 `PenaltyArena` 아래에 Field/Markings/GoalFrame/VisualNet_NoColliders/Anchors가 있고,
Project의 `Assets/PenaltyArena/Prefabs`에 `PenaltyArena.prefab`이 있어야 한다.
프리팹에는 공·선수·카메라가 없어야 한다.

## 3. 코드의 작은 조각: URP 재질

```csharp
var shader = Shader.Find("Universal Render Pipeline/Lit");
var material = new Material(shader);
material.SetColor("_BaseColor", color);
```

1. 팀 렌더러가 지원하는 URP Lit 셰이더를 찾는다.
2. 그 셰이더를 쓰는 재질을 만든다.
3. 재질의 기본 색을 정한다. 실제 생성 코드는 기존 재질이 있으면 재사용해서 참조를 유지한다.

확인 방법: Game 화면에 잔디·골대가 분홍색 오류 없이 보인다. 재질 파일의 Shader는 URP Lit 또는 URP Unlit이다.
라인·그물에는 Unlit을 써서 밝기 영향을 적게 받도록 했다.

## 4. 코드의 작은 조각: 카메라 입력

`Assets/PenaltyArena/Preview/ArenaFreeCamera.cs`는 팀의 Input System을 사용한다.

```csharp
var keyboard = Keyboard.current;
var mouse = Mouse.current;
if (keyboard.wKey.isPressed) movement += transform.forward;
var delta = mouse.delta.ReadValue() * lookSensitivity;
```

1. 연결된 키보드를 찾는다.
2. 연결된 마우스를 찾는다. 실제 코드에는 장치가 없을 때 멈추는 검사도 있다.
3. W를 누른 동안 카메라가 보고 있는 방향을 이동 방향에 더한다.
4. 마우스 이동량에 민감도를 곱한다. 실제 코드에서는 우클릭을 잡고 있을 때만 회전한다.

확인 방법: Play 후 Game 화면을 클릭한다. 우클릭+마우스=회전, WASD=이동,
Q/E=하강/상승, 휠=전후, Shift=가속, R=초기 구도, Esc=마우스 해제.
이 코드는 테스트 카메라에만 붙는다. 학습 환경이나 다른 장면에 자동으로 붙지 않는다.
Play를 끄면 카메라 구도는 저장된 값으로 돌아온다.

## 5. 자동 검증

직접 추가한 메뉴 `Penalty > A1 > Validate Arena`를 실행한다.
Console의 `ARENA_A1_VALIDATION_PASS`가 성공 표시다.
골대 안쪽 치수, 공까지 거리, 충돌 개수, URP 재질, 프리팹 이동 시 선과 충돌의 좌표를 검사한다.
Play 상태에서 이 메뉴를 실행하면 별도의 물리 장면에서 공을 떨어뜨려 지면에 멈추는지,
기둥을 맞는지, 골문 가운데가 열려 있는지도 추가로 확인한다. 일반 편집 모드에서는 치수·재질·구조만 검사한다.

`Penalty > A1 > Create Arena Preview`는 생성 메뉴다. 기존 장면 저장을 먼저 물어보고,
위 전용 경로의 프리팹·재질·테스트 장면을 다시 만든다. 수동 수정 전에는 재실행하지 않는다.
팀의 SampleScene, 빌드 장면 목록, 패키지 버전, 프로젝트 물리 설정은 생성 코드가 변경하지 않는다.

## 공식 문서

- [Unity 6.0 프리팹 저장 API](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/PrefabUtility.SaveAsPrefabAssetAndConnect.html)
- [URP 17 Lit](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@17.0/manual/lit-shader.html)
- [Input System 1.20 Mouse API](https://docs.unity3d.com/Packages/com.unity.inputsystem@1.20/api/UnityEngine.InputSystem.Mouse.html)
- [Unity 6.0 PhysicsScene.Simulate](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/PhysicsScene.Simulate.html)
- [URP의 별도 카메라 렌더 요청](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@17.0/manual/User-Render-Requests.html)

메뉴의 Penalty/A1 항목은 이 프로젝트에서 추가한 사용자 메뉴다.
