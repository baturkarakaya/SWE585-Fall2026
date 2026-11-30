using UnityEngine;

namespace Swe585.Siege
{
    internal sealed class SiegeProjectile : MonoBehaviour
    {
        private SiegeBenchmark benchmark;

        internal void Initialize(SiegeBenchmark owner)
        {
            benchmark = owner;
        }

        private void OnCollisionEnter(Collision collision)
        {
            benchmark.OnProjectileCollision(collision);
        }
    }
}
