using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Swe585.Siege
{
    public sealed class SiegeBenchmark : MonoBehaviour
    {
        private static readonly ProfilerMarker FireMarker = new("Siege.Fire");
        private static readonly ProfilerMarker ImpactMarker = new("Siege.ActivateFragments");
        private static readonly ProfilerMarker ResetMarker = new("Siege.Reset");
        private static readonly ProfilerMarker SummaryMarker = new("Siege.CaptureSummary");

        [Header("Wall")]
        [SerializeField, Min(1)] private int columns = 24;
        [SerializeField, Min(1)] private int rows = 12;
        [SerializeField, Min(0)] private int fragmentsPerImpact = 24;
        [SerializeField, Min(0.1f)] private float wallWidth = 12f;
        [SerializeField, Min(0.1f)] private float wallHeight = 6f;
        [SerializeField, Min(0.1f)] private float wallDepth = 0.6f;
        [SerializeField, Min(1)] private int depthLayers = 1;
        [SerializeField] private bool staggerBrickRows;
        [SerializeField] private Vector3 fragmentLaunchVelocity = new(0f, 0f, 3f);
        [SerializeField] private Material wallMaterial = null;

        [Header("Pilot capture")]
        [SerializeField, Min(0.1f)] private float captureSeconds = 3f;

        [Header("Sleeping experiment")]
        [Tooltip("Set activated fragments' sleep threshold to zero for a comparison run.")]
        [SerializeField] private bool preventFragmentSleeping;
        [Tooltip("Count sleeping fragments once, after the timed capture finishes.")]
        [SerializeField] private bool reportSleepingFragments;

        private readonly List<float> frameTimesMs = new(4096);
        private Rigidbody[] blocks;
        private Vector3[] initialPositions;
        private int[] activationOrder;
        private Transform wallRoot;
        private Rigidbody cannonball;
        private Vector3 impactTarget;
        private Vector3 launchPosition;
        private int activatedCount;
        private bool fireRequested;
        private bool resetRequested;
        private bool shotFired;
        private bool wallHit;
        private bool capturing;
        private int impactFrame;
        private float capturedSeconds;
        private bool trialPreventsSleeping;

        private void Awake()
        {
            BuildWall();
            BuildCannonball();
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                fireRequested |= keyboard.spaceKey.wasPressedThisFrame;
                resetRequested |= keyboard.rKey.wasPressedThisFrame;
            }

            if (capturing && Time.frameCount > impactFrame)
            {
                RecordFrame();
            }
        }

        private void FixedUpdate()
        {
            if (resetRequested)
            {
                ResetTrial();
            }
            else if (fireRequested && !shotFired)
            {
                Fire();
            }

            fireRequested = false;
            resetRequested = false;
        }

        private void BuildWall()
        {
            float cellWidth = wallWidth / columns;
            float cellHeight = wallHeight / rows;
            float cellDepth = wallDepth / depthLayers;
            float gap = Mathf.Min(0.025f, 0.1f * Mathf.Min(cellWidth, cellHeight));
            float brickDepth = depthLayers == 1 ? cellDepth : cellDepth - Mathf.Min(gap, cellDepth * 0.1f);

            wallRoot = new GameObject("Wall Blocks").transform;
            wallRoot.SetParent(transform, false);
            blocks = new Rigidbody[columns * rows * depthLayers];
            initialPositions = new Vector3[blocks.Length];
            activationOrder = new int[blocks.Length];
            for (int index = 0; index < blocks.Length; index++)
            {
                int faceCell = index / depthLayers;
                int column = faceCell % columns;
                int row = faceCell / columns;
                int layer = index % depthLayers;
                // Offset the joints in alternating courses; keep both ends of the wall flush.
                float offset = staggerBrickRows && (row + layer) % 2 != 0 ? cellWidth * 0.45f : 0f;
                float left = column * cellWidth + (column == 0 ? 0f : offset);
                float right = (column + 1) * cellWidth + (column == columns - 1 ? 0f : offset);
                var center = new Vector3(-wallWidth / 2f + (left + right) * 0.5f,
                    (row + 0.5f) * cellHeight, -wallDepth / 2f + (layer + 0.5f) * cellDepth);
                var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.name = $"Block {column}, {row}, {layer}";
                block.transform.SetParent(wallRoot, false);
                block.transform.localPosition = center;
                block.transform.localScale = new Vector3(right - left - gap, cellHeight - gap, brickDepth);
                if (wallMaterial != null)
                {
                    block.GetComponent<Renderer>().sharedMaterial = wallMaterial;
                }

                var body = block.AddComponent<Rigidbody>();
                body.isKinematic = true;
                blocks[index] = body;
                initialPositions[index] = body.position;
                activationOrder[index] = index;
            }

            int centerBlock = ((rows / 2) * columns + columns / 2) * depthLayers;
            impactTarget = initialPositions[centerBlock];
            launchPosition = impactTarget - transform.forward * 10f;
            Array.Sort(activationOrder, CompareDistanceToTarget);
        }

        private int CompareDistanceToTarget(int first, int second)
        {
            float firstDistance = FaceDistance(first);
            float secondDistance = FaceDistance(second);
            int comparison = firstDistance.CompareTo(secondDistance);
            return comparison == 0 ? first.CompareTo(second) : comparison;
        }

        private float FaceDistance(int index)
        {
            // Rank the entire depth of each section together so a hit can open a breach.
            int cell = index / depthLayers;
            float x = (cell % columns - columns / 2) * (wallWidth / columns);
            float y = (cell / columns - rows / 2) * (wallHeight / rows);
            return x * x + y * y;
        }

        private void BuildCannonball()
        {
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "Cannonball";
            ball.transform.SetParent(transform, false);
            ball.transform.position = launchPosition;
            ball.transform.localScale = Vector3.one * 0.4f;
            cannonball = ball.AddComponent<Rigidbody>();
            cannonball.mass = 4f;
            cannonball.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            ball.AddComponent<SiegeProjectile>().Initialize(this);
            ball.SetActive(false);
        }

        private void Fire()
        {
            using (FireMarker.Auto())
            {
                shotFired = true;
                cannonball.transform.SetPositionAndRotation(launchPosition, Quaternion.identity);
                cannonball.gameObject.SetActive(true);
                cannonball.useGravity = false;
                cannonball.angularVelocity = Vector3.zero;
                cannonball.linearVelocity = transform.forward * 20f;
            }
        }

        internal void OnProjectileCollision(Collision collision)
        {
            var targetBody = collision.rigidbody;
            if (wallHit || targetBody == null || targetBody.transform.parent != wallRoot)
            {
                return;
            }

            using (ImpactMarker.Auto())
            {
                wallHit = true;
                cannonball.useGravity = true;
                trialPreventsSleeping = preventFragmentSleeping;
                activatedCount = Mathf.Clamp(fragmentsPerImpact, 0, blocks.Length);
                for (int index = 0; index < activatedCount; index++)
                {
                    var body = blocks[activationOrder[index]];
                    if (trialPreventsSleeping)
                    {
                        body.sleepThreshold = 0f;
                    }
                    body.isKinematic = false;
                    // A fixed push makes the pilot visibly open a gap for every nonzero load.
                    body.linearVelocity = transform.TransformDirection(fragmentLaunchVelocity);
                }

                impactFrame = Time.frameCount;
                capturedSeconds = 0f;
                frameTimesMs.Clear();
                capturing = true;
            }
        }

        private void RecordFrame()
        {
            float seconds = Time.unscaledDeltaTime;
            frameTimesMs.Add(seconds * 1000f);
            capturedSeconds += seconds;
            if (capturedSeconds < captureSeconds)
            {
                return;
            }

            capturing = false;
            using (SummaryMarker.Auto())
            {
                frameTimesMs.Sort();
                int sampleCount = frameTimesMs.Count;
                float averageMs = capturedSeconds * 1000f / sampleCount;
                int p95Index = Mathf.CeilToInt(sampleCount * 0.95f) - 1;
                Debug.Log($"Siege pilot | activated {activatedCount}/{blocks.Length} blocks | " +
                    $"{sampleCount} frames in {capturedSeconds:F2} s | " +
                    $"mean {averageMs:F2} ms | p95 {frameTimesMs[p95Index]:F2} ms | " +
                    $"mean FPS {1000f / averageMs:F1}", this);
                if (reportSleepingFragments)
                {
                    int sleeping = 0;
                    for (int index = 0; index < activatedCount; index++)
                    {
                        if (blocks[activationOrder[index]].IsSleeping()) sleeping++;
                    }
                    Debug.Log($"Siege sleeping | mode {(trialPreventsSleeping ? "threshold zero" : "default")} | " +
                        $"after {capturedSeconds:F2} s | sleeping {sleeping}/{activatedCount} | " +
                        $"awake {activatedCount - sleeping}/{activatedCount}", this);
                }
            }
        }

        private void ResetTrial()
        {
            using (ResetMarker.Auto())
            {
                cannonball.gameObject.SetActive(false);
                for (int index = 0; index < activatedCount; index++)
                {
                    int blockIndex = activationOrder[index];
                    var body = blocks[blockIndex];
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.isKinematic = true;
                    if (trialPreventsSleeping)
                    {
                        body.sleepThreshold = Physics.sleepThreshold;
                    }
                    body.position = initialPositions[blockIndex];
                    body.rotation = wallRoot.rotation;
                }

                activatedCount = 0;
                shotFired = false;
                wallHit = false;
                capturing = false;
            }
        }
    }
}
