using UnityEngine;

namespace HanRiverRPG
{
    /// <summary>
    /// Lightweight generated hit flash. It needs no prefab or imported texture, which
    /// makes newly generated maps immediately playable while bespoke VFX are authored.
    /// </summary>
    public sealed class SkillEffect2D : MonoBehaviour
    {
        private static Sprite sharedSprite;

        private SpriteRenderer effectRenderer;
        private Color startColor;
        private Vector3 startScale;
        private float duration;
        private float elapsed;

        public static SkillEffect2D Spawn(Vector2 position, Vector2 size, Color color, float lifetime = 0.18f)
        {
            GameObject effectObject = new GameObject("Skill Hit Effect");
            effectObject.transform.position = new Vector3(position.x, position.y, -0.25f);

            SpriteRenderer renderer = effectObject.AddComponent<SpriteRenderer>();
            renderer.sprite = GetSharedSprite();
            renderer.sortingOrder = 100;

            SkillEffect2D effect = effectObject.AddComponent<SkillEffect2D>();
            effect.Initialize(renderer, size, color, lifetime);
            return effect;
        }

        public void Initialize(SpriteRenderer renderer, Vector2 size, Color color, float lifetime)
        {
            effectRenderer = renderer;
            duration = Mathf.Max(0.02f, lifetime);
            elapsed = 0f;

            startColor = color;
            startColor.a = Mathf.Min(color.a <= 0f ? 0.35f : color.a, 0.42f);
            effectRenderer.color = startColor;

            startScale = new Vector3(Mathf.Max(0.05f, size.x), Mathf.Max(0.05f, size.y), 1f);
            transform.localScale = startScale * 0.72f;
        }

        private void Update()
        {
            if (effectRenderer == null)
            {
                Destroy(gameObject);
                return;
            }

            elapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(elapsed / duration);
            float eased = 1f - (1f - progress) * (1f - progress);
            transform.localScale = Vector3.LerpUnclamped(startScale * 0.72f, startScale * 1.08f, eased);

            Color fadedColor = startColor;
            fadedColor.a = startColor.a * (1f - progress);
            effectRenderer.color = fadedColor;

            if (progress >= 1f)
            {
                Destroy(gameObject);
            }
        }

        private static Sprite GetSharedSprite()
        {
            if (sharedSprite != null)
            {
                return sharedSprite;
            }

            Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                name = "Generated Skill Effect Texture",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixel(0, 0, Color.white);
            texture.Apply(false, true);

            sharedSprite = Sprite.Create(texture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
            sharedSprite.name = "Generated Skill Effect Sprite";
            sharedSprite.hideFlags = HideFlags.HideAndDontSave;
            return sharedSprite;
        }
    }
}
