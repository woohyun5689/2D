using System;
using System.Collections.Generic;
using UnityEngine;

namespace HanRiverRPG
{
    [Serializable]
    public sealed class MapSpawnPoint
    {
        [SerializeField, Tooltip("포탈과 저장 데이터에서 참조할 스폰 지점 ID입니다.")]
        private string spawnId = "default";

        [SerializeField, Tooltip("맵 로컬 좌표 기준 생성 위치입니다.")]
        private Vector2 position;

        [SerializeField, Tooltip("생성 직후 캐릭터가 오른쪽을 바라볼지 정합니다.")]
        private bool faceRight = true;

        public string SpawnId => spawnId;
        public Vector2 Position => position;
        public bool FaceRight => faceRight;

        internal void Validate(int index)
        {
            spawnId = string.IsNullOrWhiteSpace(spawnId) ? $"spawn_{index}" : spawnId.Trim();
        }
    }

    [Serializable]
    public sealed class MapExitDefinition
    {
        [SerializeField, Tooltip("코드와 디버그 화면에서 사용할 출구 ID입니다.")]
        private string exitId = "exit";

        [SerializeField, Tooltip("출구 트리거의 맵 로컬 중심 위치입니다.")]
        private Vector2 triggerCenter;

        [SerializeField, Tooltip("출구 트리거의 너비와 높이입니다.")]
        private Vector2 triggerSize = Vector2.one;

        [SerializeField, Tooltip("이 출구로 이동할 목적지 맵입니다.")]
        private MapDefinition destinationMap;

        [SerializeField, Tooltip("목적지 맵에서 생성할 스폰 지점 ID입니다.")]
        private string destinationSpawnId = "default";

        public string ExitId => exitId;
        public Vector2 TriggerCenter => triggerCenter;
        public Vector2 TriggerSize => triggerSize;
        public MapDefinition DestinationMap => destinationMap;
        public string DestinationSpawnId => destinationSpawnId;

        internal void Validate(int index)
        {
            exitId = string.IsNullOrWhiteSpace(exitId) ? $"exit_{index}" : exitId.Trim();
            triggerSize.x = Mathf.Max(0.01f, Mathf.Abs(triggerSize.x));
            triggerSize.y = Mathf.Max(0.01f, Mathf.Abs(triggerSize.y));
            destinationSpawnId = string.IsNullOrWhiteSpace(destinationSpawnId)
                ? "default"
                : destinationSpawnId.Trim();
        }
    }

    /// <summary>Designer-editable Korean location, scene, art, audio, and traversal data for a map.</summary>
    [CreateAssetMenu(fileName = "Map_New", menuName = "Han River RPG/Data/Map Definition")]
    public sealed class MapDefinition : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField, Tooltip("저장 데이터와 코드에서 사용할 고유 ID입니다. 출시 후에는 변경하지 않는 것이 좋습니다.")]
        private string mapId = "map.new";

        [SerializeField, Tooltip("게임 UI에 표시할 맵 이름입니다.")]
        private string displayName = "새 지역";

        [SerializeField, TextArea(3, 8), Tooltip("월드맵 또는 지역 입장 UI에 표시할 설명입니다.")]
        private string description;

        [Header("Korean Setting")]
        [SerializeField, Tooltip("시/도 단위 배경 지역입니다. 예: 서울특별시, 부산광역시")]
        private string province = "서울특별시";

        [SerializeField, Tooltip("구/군 또는 동 단위 배경 지역입니다. 예: 마포구 연남동")]
        private string district;

        [SerializeField, Tooltip("맵의 한국적 특징을 나타내는 랜드마크입니다. 예: 한강공원, 전통시장")]
        private string landmark;

        [SerializeField, Tooltip("기획 및 아트 검색에 사용할 테마 태그입니다.")]
        private List<string> themeTags = new List<string>();

        [Header("Scene and Bounds")]
        [SerializeField, Tooltip("Build Settings에 등록된 Unity 씬 이름입니다.")]
        private string sceneName;

        [SerializeField, Tooltip("한 씬 안에서 동적으로 생성할 경우 사용할 맵 루트 프리팹입니다.")]
        private GameObject mapPrefab;

        [SerializeField, Tooltip("캐릭터가 이동할 수 있는 맵 로컬 영역입니다.")]
        private Rect playableArea = new Rect(-20f, -10f, 40f, 20f);

        [SerializeField, Min(1), Tooltip("월드맵에 표시할 권장 레벨입니다.")]
        private int recommendedLevel = 1;

        [Header("Presentation")]
        [SerializeField, Tooltip("월드맵이나 로딩 화면에 표시할 미리보기 이미지입니다.")]
        private Sprite previewImage;

        [SerializeField, Tooltip("먼 배경부터 가까운 배경 순서로 배치할 패럴랙스 이미지입니다.")]
        private List<Sprite> parallaxLayers = new List<Sprite>();

        [SerializeField, Tooltip("카메라 배경과 안개 등에 사용할 대표 하늘색입니다.")]
        private Color skyColor = new Color(0.55f, 0.8f, 1f, 1f);

        [SerializeField, Tooltip("지역에서 반복 재생할 배경 음악입니다.")]
        private AudioClip backgroundMusic;

        [SerializeField, Tooltip("지역에서 반복 재생할 환경음입니다.")]
        private AudioClip ambience;

        [Header("Traversal")]
        [SerializeField, Tooltip("맵에 진입할 때 별도 지정이 없으면 사용할 스폰 ID입니다.")]
        private string defaultSpawnId = "default";

        [SerializeField, Tooltip("플레이어가 생성될 수 있는 위치 목록입니다.")]
        private List<MapSpawnPoint> spawnPoints = new List<MapSpawnPoint>();

        [SerializeField, Tooltip("다른 맵으로 연결되는 출구 목록입니다.")]
        private List<MapExitDefinition> exits = new List<MapExitDefinition>();

        public string MapId => mapId;
        public string DisplayName => displayName;
        public string Description => description;
        public string Province => province;
        public string District => district;
        public string Landmark => landmark;
        public IReadOnlyList<string> ThemeTags => themeTags;
        public string SceneName => sceneName;
        public GameObject MapPrefab => mapPrefab;
        public Rect PlayableArea => playableArea;
        public int RecommendedLevel => recommendedLevel;
        public Sprite PreviewImage => previewImage;
        public IReadOnlyList<Sprite> ParallaxLayers => parallaxLayers;
        public Color SkyColor => skyColor;
        public AudioClip BackgroundMusic => backgroundMusic;
        public AudioClip Ambience => ambience;
        public string DefaultSpawnId => defaultSpawnId;
        public IReadOnlyList<MapSpawnPoint> SpawnPoints => spawnPoints;
        public IReadOnlyList<MapExitDefinition> Exits => exits;

        public bool TryGetSpawnPoint(string spawnId, out MapSpawnPoint spawnPoint)
        {
            if (!string.IsNullOrWhiteSpace(spawnId))
            {
                for (int i = 0; i < spawnPoints.Count; i++)
                {
                    MapSpawnPoint candidate = spawnPoints[i];
                    if (candidate != null &&
                        string.Equals(candidate.SpawnId, spawnId, StringComparison.Ordinal))
                    {
                        spawnPoint = candidate;
                        return true;
                    }
                }
            }

            spawnPoint = null;
            return false;
        }

        public bool TryGetDefaultSpawnPoint(out MapSpawnPoint spawnPoint)
        {
            if (TryGetSpawnPoint(defaultSpawnId, out spawnPoint))
            {
                return true;
            }

            if (spawnPoints.Count > 0 && spawnPoints[0] != null)
            {
                spawnPoint = spawnPoints[0];
                return true;
            }

            spawnPoint = null;
            return false;
        }

        private void OnValidate()
        {
            mapId = string.IsNullOrWhiteSpace(mapId) ? name : mapId.Trim();
            displayName = string.IsNullOrWhiteSpace(displayName) ? name : displayName.Trim();
            province = province == null ? string.Empty : province.Trim();
            district = district == null ? string.Empty : district.Trim();
            landmark = landmark == null ? string.Empty : landmark.Trim();
            sceneName = sceneName == null ? string.Empty : sceneName.Trim();
            playableArea.width = Mathf.Max(0.01f, Mathf.Abs(playableArea.width));
            playableArea.height = Mathf.Max(0.01f, Mathf.Abs(playableArea.height));
            recommendedLevel = Mathf.Max(1, recommendedLevel);
            defaultSpawnId = string.IsNullOrWhiteSpace(defaultSpawnId)
                ? "default"
                : defaultSpawnId.Trim();

            if (themeTags == null)
            {
                themeTags = new List<string>();
            }

            if (parallaxLayers == null)
            {
                parallaxLayers = new List<Sprite>();
            }

            if (spawnPoints == null)
            {
                spawnPoints = new List<MapSpawnPoint>();
            }

            if (exits == null)
            {
                exits = new List<MapExitDefinition>();
            }

            for (int i = 0; i < spawnPoints.Count; i++)
            {
                spawnPoints[i]?.Validate(i);
            }

            for (int i = 0; i < exits.Count; i++)
            {
                exits[i]?.Validate(i);
            }
        }
    }
}
