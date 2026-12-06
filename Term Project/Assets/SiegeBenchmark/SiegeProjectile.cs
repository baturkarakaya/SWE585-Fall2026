using UnityEngine;

namespace Swe585.Siege
{
    internal sealed class SiegeProjectile : MonoBehaviour
    {
        private SiegeBenchmark benchmark;
        private Rigidbody body;

        internal void Initialize(SiegeBenchmark owner, Rigidbody projectileBody)
        {
            benchmark = owner;
            body = projectileBody;
        }

        private void OnCollisionEnter(Collision collision)
        {
            benchmark.OnProjectileCollision(collision, body);
        }
    }
}
