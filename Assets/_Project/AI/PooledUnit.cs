using UnityEngine;

namespace DebtDungeon.AI
{
    /// <summary>
    /// Attached automatically to pooled enemy instances so death and floor cleanup
    /// </summary>
    public class PooledUnit : MonoBehaviour
    {
        public GameObject SourcePrefab { get; private set; }
        public bool IsInPool { get; set; }

        public void SetSourcePrefab(GameObject prefab)
        {
            SourcePrefab = prefab;
        }

        public void ReturnToPool()
        {
            UnitPoolManager.Despawn(gameObject);
        }
    }
}
