using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    /// <summary>
    /// Manages a pool of enemy units to reduce instantiation overhead. Use Spawn() to get an instance of a prefab, and Despawn() to return it to the pool.
    /// Pooled units are automatically tagged with a PooledUnit2D component that handles returning to the pool on death or floor cleanup.
    /// </summary>
    public static class UnitPoolManager
    {
        private static readonly Dictionary<GameObject, Queue<GameObject>> _pools = new Dictionary<GameObject, Queue<GameObject>>();
        private static Transform _poolRoot;
        private static readonly FieldInfo _hasBeenDamagedField = typeof(WorldHealthBar).GetField(
            "_hasBeenDamaged",
            BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo _rigStateField = typeof(SpriteRig2D).GetField(
            "_state",
            BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo _isDeadField = typeof(Health).GetField(
            "_isDead",
            BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _invulnerableUntilField = typeof(Health).GetField(
            "_invulnerableUntil",
            BindingFlags.Instance | BindingFlags.NonPublic);

        public static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            if (prefab == null)
            {
                return null;
            }

            if (!_pools.TryGetValue(prefab, out Queue<GameObject> queue))
            {
                queue = new Queue<GameObject>();
                _pools[prefab] = queue;
            }

            while (queue.Count > 0)
            {
                GameObject candidate = queue.Dequeue();
                if (candidate == null)
                {
                    continue;
                }

                candidate.transform.SetParent(null);
                // Dec 13 (Chris/Claude): un-parenting from the DontDestroyOnLoad pool root leaves the unit in the
                // DontDestroyOnLoad scene, so it would survive a retry or a return to the main menu as a ghost
                // enemy. Move it back into the scene being played, which unloads it normally.
                SceneManager.MoveGameObjectToScene(candidate, SceneManager.GetActiveScene());
                candidate.transform.SetPositionAndRotation(position, rotation);
                ResetUnitComponents(candidate);
                candidate.SetActive(true);

                if (candidate.TryGetComponent(out PooledUnit pooled))
                {
                    pooled.IsInPool = false;
                }

                return candidate;
            }

            GameObject created = Object.Instantiate(prefab, position, rotation);
            PooledUnit tag = created.GetComponent<PooledUnit>();
            if (tag == null)
            {
                tag = created.AddComponent<PooledUnit>();
            }
            tag.SetSourcePrefab(prefab);
            tag.IsInPool = false;
            return created;
        }

        public static void Despawn(GameObject unitObj)
        {
            if (unitObj == null)
            {
                return;
            }

            PooledUnit tag = unitObj.GetComponent<PooledUnit>();
            if (tag == null || tag.SourcePrefab == null)
            {
                Object.Destroy(unitObj);
                return;
            }

            if (tag.IsInPool)
            {
                return;
            }

            tag.IsInPool = true;
            unitObj.SetActive(false);

            if (_poolRoot == null)
            {
                GameObject rootObj = new GameObject("[UnitPool]");
                Object.DontDestroyOnLoad(rootObj);
                _poolRoot = rootObj.transform;
            }

            unitObj.transform.SetParent(_poolRoot);

            if (!_pools.TryGetValue(tag.SourcePrefab, out Queue<GameObject> queue))
            {
                queue = new Queue<GameObject>();
                _pools[tag.SourcePrefab] = queue;
            }

            queue.Enqueue(unitObj);
        }

        public static void DespawnDelayed(MonoBehaviour runner, GameObject unitObj, float delaySeconds)
        {
            if (unitObj == null)
            {
                return;
            }

            if (delaySeconds <= 0f || runner == null || !runner.gameObject.activeInHierarchy)
            {
                Despawn(unitObj);
                return;
            }

            runner.StartCoroutine(DespawnAfterRoutine(unitObj, delaySeconds));
        }

        private static IEnumerator DespawnAfterRoutine(GameObject unitObj, float delaySeconds)
        {
            yield return new WaitForSeconds(delaySeconds);
            Despawn(unitObj);
        }

        private static void ResetUnitComponents(GameObject unitObj)
        {
            if (unitObj.TryGetComponent(out Health health))
            {
                _isDeadField?.SetValue(health, false);
                _invulnerableUntilField?.SetValue(health, 0f);
                health.SetInvulnerable(false);
                WorldHealthBar healthBar = unitObj.GetComponentInChildren<WorldHealthBar>(true);
                if (healthBar != null)
                {
                    _hasBeenDamagedField?.SetValue(healthBar, false);
                }
                health.SetMaxHealth(health.MaxHealth, refill: true);
            }

            if (unitObj.TryGetComponent(out Collider2D col))
            {
                col.enabled = true;
            }

            if (unitObj.TryGetComponent(out Rigidbody2D rb))
            {
                rb.linearVelocity = Vector2.zero;
                rb.angularVelocity = 0f;
            }

            if (unitObj.TryGetComponent(out SpriteRenderer sr))
            {
                sr.color = Color.white;
            }

            if (unitObj.TryGetComponent(out FactionAI2D ai))
            {
                ai.enabled = true;
                ai.ResetForPool();
            }

            if (unitObj.TryGetComponent(out GoblinCivilian civ))
            {
                civ.enabled = true;
                civ.ResetForPool();
            }

            if (unitObj.TryGetComponent(out SpriteRig2D rig))
            {
                _rigStateField?.SetValue(rig, 0); // RigState.Locomotion
                rig.ReturnToIdle();
            }
        }
    }
}
