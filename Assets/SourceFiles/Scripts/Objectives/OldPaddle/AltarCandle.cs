using DonkaPhiPisa.Inventory;
using UnityEngine;

namespace DonkaPhiPisa.Objectives.OldPaddle
{
    /// <summary>
    /// One of the altar's four candles: look at it holding the Lighter and press E to light it.
    /// Added to each candle by StoneAltar at start-up. Only shows the prompt; pressing E goes to the altar
    /// (the networked object), which lights the unlit candle closest to that player.
    /// </summary>
    public class AltarCandle : MonoBehaviour, IInteractable
    {
        [HideInInspector] public StoneAltar altar;
        [HideInInspector] public int index;

        public string GetPrompt(PlayerInteractor player) => "Light candle";

        // shown whenever you hold the lighter at an unlit candle; if the paddle isn't whole yet, pressing E shows a
        // message saying to assemble it first (StoneAltar.ServerInteract)
        public bool CanInteract(PlayerInteractor player)
        {
            if (altar == null || altar.IsCandleLit(index)) return false;
            return StoneAltar.HoldingLighter(player);
        }

        // E goes to the altar (the NetworkIdentity's root), never here; kept for completeness
        public void ServerInteract(PlayerInteractor player)
        {
            if (altar != null) altar.ServerInteract(player);
        }
    }

    /// <summary>A lit candle's flame: it flares up when lit, then sways and flickers.</summary>
    public class CandleFlame : MonoBehaviour
    {
        /// <summary>Extra height for the flame (the altar's ritual makes them flare up).</summary>
        [HideInInspector] public float boost = 1f;

        private Vector3 _base;
        private float _seed, _litAt;

        private void Awake()
        {
            _base = transform.localScale;
            _seed = Random.value * 50f;
        }

        private void OnEnable() => _litAt = Time.time;

        private void Update()
        {
            float grow = Mathf.SmoothStep(0.15f, 1f, (Time.time - _litAt) / 0.35f);
            float flare = (1f + Mathf.Max(0f, 0.6f - (Time.time - _litAt)) * 0.8f) * boost; // a bigger flame for a moment
            if (DonkaPhiPisa.UI.GameSettings.ReduceFlashing) { transform.localScale = new Vector3(_base.x, _base.y * boost, _base.z) * grow; return; }
            float t = Time.time * 7f + _seed;
            float w = 1f + (Mathf.PerlinNoise(t, _seed) - 0.5f) * 0.25f;
            float h = 1f + (Mathf.PerlinNoise(_seed, t * 1.3f) - 0.5f) * 0.45f;
            transform.localScale = new Vector3(_base.x * w, _base.y * h * flare, _base.z * w) * grow;
            transform.localRotation = Quaternion.Euler((Mathf.PerlinNoise(t * 0.6f, 4f) - 0.5f) * 14f, 0f,
                (Mathf.PerlinNoise(t * 0.6f, 9f) - 0.5f) * 14f);
        }
    }
}
