using System.Collections.Generic;
using DebtDungeon.Core;
using DebtDungeon.FloorGen;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// QA fix (card "Spawn Room is not safe"): seals the start room's doorways with glowing barriers when a floor is built.
    /// They sit on the Walls layer, so enemies can't walk or see through them; the player's colliders ignore them.
    /// When the player walks up to one (or is out of the start room some other way), they all fade for the rest of the floor.
    /// Lives on the Floor prefab next to SignPlacer.
    /// </summary>
    [DisallowMultipleComponent]
    public class StartRoomBarriers : MonoBehaviour
    {
        [SerializeField] private Color _color = new Color(0.55f, 0.4f, 1f, 0.6f);
        [Tooltip("The barriers drop when the player gets this close to one.")]
        [SerializeField] private float _dropDistance = 1.5f;
        [SerializeField] private float _fadeSeconds = 0.5f;
        [SerializeField] private float _pulseSpeed = 3f;

        private static Sprite _sprite;

        private readonly List<SpriteRenderer> _barriers = new List<SpriteRenderer>();
        private IFloorQuery _floor;
        private Vector2Int _startChunk;
        private PlayerBootstrap _playerBootstrap;
        private Transform _player;
        private bool _dropping;
        private float _fadeTimer;

        private void OnEnable()
        {
            GameEvents.FloorGenerated += OnFloorGenerated;
        }

        private void OnDisable()
        {
            GameEvents.FloorGenerated -= OnFloorGenerated;
        }

        private void OnFloorGenerated(IFloorQuery floor)
        {
            ClearBarriers();
            _floor = floor;
            _player = null; // new barriers still need the player's collisions ignored
            _dropping = false;
            if (floor == null)
            {
                return;
            }

            int wallsLayer = LayerMask.NameToLayer("Walls");
            if (wallsLayer < 0)
            {
                Debug.LogWarning("StartRoomBarriers needs a Walls layer.", this);
                return;
            }

            _startChunk = floor.TileToChunkCell(floor.WorldToCell(floor.PlayerStart));
            foreach (Vector2Int tile in StartRoomDoorways.Find(floor))
            {
                _barriers.Add(CreateBarrier(floor.CellToWorld(tile), wallsLayer));
            }
        }

        private void Update()
        {
            if (_barriers.Count == 0)
            {
                return;
            }

            // The player may be placed after this listener runs, so it's found here instead of in OnFloorGenerated
            if (_player == null && !TryFindPlayer())
            {
                return;
            }

            if (_dropping)
            {
                Fade();
                return;
            }

            SetAlpha(_color.a * (0.75f + 0.25f * Mathf.Sin(Time.time * _pulseSpeed)));
            if (IsPlayerLeaving())
            {
                StartDrop();
            }
        }

        private SpriteRenderer CreateBarrier(Vector3 position, int layer)
        {
            GameObject barrier = new GameObject("StartRoomBarrier");
            barrier.transform.position = position;
            barrier.layer = layer;

            SpriteRenderer spriteRenderer = barrier.AddComponent<SpriteRenderer>();
            spriteRenderer.sprite = GetSprite();
            spriteRenderer.color = _color;
            spriteRenderer.sortingLayerName = "Actors";

            BoxCollider2D barrierCollider = barrier.AddComponent<BoxCollider2D>();
            barrierCollider.size = Vector2.one; // one tile
            return spriteRenderer;
        }

        private bool TryFindPlayer()
        {
            if (_playerBootstrap == null)
            {
                _playerBootstrap = FindFirstObjectByType<PlayerBootstrap>();
            }

            if (_playerBootstrap == null || _playerBootstrap.PlayerObject == null)
            {
                return false;
            }

            _player = _playerBootstrap.PlayerObject.transform;
            Collider2D[] playerColliders = _player.GetComponentsInChildren<Collider2D>();
            foreach (SpriteRenderer barrier in _barriers)
            {
                Collider2D barrierCollider = barrier.GetComponent<Collider2D>();
                foreach (Collider2D playerCollider in playerColliders)
                {
                    Physics2D.IgnoreCollision(barrierCollider, playerCollider);
                }
            }

            return true;
        }

        // Near a barrier, or already outside the start chunk (a blink, for example)
        private bool IsPlayerLeaving()
        {
            if (_floor.TileToChunkCell(_floor.WorldToCell(_player.position)) != _startChunk)
            {
                return true;
            }

            foreach (SpriteRenderer barrier in _barriers)
            {
                if (Vector2.Distance(barrier.transform.position, _player.position) <= _dropDistance)
                {
                    return true;
                }
            }

            return false;
        }

        // Colliders go off right away so nothing is blocked while the barriers fade
        private void StartDrop()
        {
            _dropping = true;
            _fadeTimer = 0f;
            foreach (SpriteRenderer barrier in _barriers)
            {
                barrier.GetComponent<Collider2D>().enabled = false;
            }
        }

        private void Fade()
        {
            _fadeTimer += Time.deltaTime;
            SetAlpha(_color.a * (1f - _fadeTimer / _fadeSeconds));
            if (_fadeTimer >= _fadeSeconds)
            {
                ClearBarriers();
            }
        }

        private void SetAlpha(float alpha)
        {
            Color color = _color;
            color.a = Mathf.Max(0f, alpha);
            foreach (SpriteRenderer barrier in _barriers)
            {
                barrier.color = color;
            }
        }

        private void ClearBarriers()
        {
            foreach (SpriteRenderer barrier in _barriers)
            {
                if (barrier != null)
                {
                    Destroy(barrier.gameObject);
                }
            }

            _barriers.Clear();
        }

        // A plain 1 x 1 unit square, made once and shared
        private static Sprite GetSprite()
        {
            if (_sprite == null)
            {
                Texture2D texture = Texture2D.whiteTexture;
                _sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), texture.width);
            }

            return _sprite;
        }
    }
}
