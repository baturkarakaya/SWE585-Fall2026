using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;

namespace Swe585.Siege
{
    public sealed class SiegeExperimentRunner : MonoBehaviour
    {
        private struct ExperimentCase
        {
            public string group;
            public string levelLabel;
            public SiegeRunConfig config;
            public float fixedTimestep;
            public int solverIterations;
            public int solverVelocityIterations;
            public bool saveProfilerCapture;
        }

        [Header("Target")]
        [SerializeField] private SiegeBenchmark benchmark;

        [Header("Automation")]
        [SerializeField] private bool startOnPlay = true;
        [Tooltip("Number of repeated trials per experiment configuration.")]
        [SerializeField, Range(1, 5)] private int repetitions = 3;
        [Tooltip("If > 0, overrides Capture Seconds on SiegeBenchmark for every automated run.")]
        [SerializeField, Min(0f)] private float captureSecondsOverride = 20f;
        [SerializeField, Min(0.1f)] private float settleBeforeFireSeconds = 0.3f;
        [SerializeField, Min(0.1f)] private float waitBetweenRunsSeconds = 0.5f;
        [SerializeField, Min(1f)] private float impactTimeoutSeconds = 10f;

        [Header("Unity Profiler")]
        [Tooltip("Also record Unity Profiler .raw captures for Trial 1 of Baseline and selected extreme runs (large files).")]
        [SerializeField] private bool captureKeyProfilerRawFiles;

        private readonly List<ExperimentCase> queue = new();
        private SiegeRunResult? latestResult;
        private float originalFixedTimestep;
        private int originalSolverIterations;
        private int originalSolverVelocityIterations;
        private string csvPath;
        private bool running;
        private bool previousProfilerEnabled;
        private bool previousBinaryLog;
        private string previousLogFile;

        private void Awake()
        {
            if (benchmark == null)
            {
                benchmark = FindFirstObjectByType<SiegeBenchmark>();
            }

            originalFixedTimestep = Time.fixedDeltaTime;
            originalSolverIterations = Physics.defaultSolverIterations;
            originalSolverVelocityIterations = Physics.defaultSolverVelocityIterations;
        }

        private void Start()
        {
            if (startOnPlay && benchmark != null)
            {
                StartSuite();
            }
        }

        private void OnDestroy()
        {
            if (benchmark != null)
            {
                benchmark.RunCompleted -= HandleRunCompleted;
            }
            RestorePhysicsGlobals();
            StopProfilerFileCapture();
        }

        [ContextMenu("Start Automated Suite")]
        public void StartSuite()
        {
            if (running || benchmark == null)
            {
                return;
            }

            BuildExperimentQueue();
            InitializeCsv();
            benchmark.RunCompleted += HandleRunCompleted;
            StartCoroutine(RunSuiteCoroutine());
        }

        [ContextMenu("Capture Baseline Profiler Only")]
        public void CaptureBaselineProfilerOnly()
        {
            if (running || benchmark == null)
            {
                return;
            }

            if (!Application.isPlaying)
            {
                Debug.LogWarning("SiegeExperimentRunner | Enter Play Mode first, then run 'Capture Baseline Profiler Only'.", this);
                return;
            }

            BuildExperimentQueue();
            if (queue.Count == 0)
            {
                return;
            }

            benchmark.RunCompleted += HandleRunCompleted;
            StartCoroutine(RunSingleProfilerCaptureCoroutine(queue[0]));
        }

        private IEnumerator RunSingleProfilerCaptureCoroutine(ExperimentCase exp)
        {
            running = true;
            bool previousCaptureFlag = captureKeyProfilerRawFiles;
            captureKeyProfilerRawFiles = true;
            exp.saveProfilerCapture = true;

            Debug.Log($"SiegeExperimentRunner | Single Profiler capture: {exp.group} -> {exp.levelLabel} (Trial 1)", this);

            Time.fixedDeltaTime = exp.fixedTimestep;
            Physics.defaultSolverIterations = exp.solverIterations;
            Physics.defaultSolverVelocityIterations = exp.solverVelocityIterations;

            latestResult = null;
            benchmark.ApplyConfigAndRebuild(exp.config);
            yield return new WaitForSecondsRealtime(settleBeforeFireSeconds);

            StartProfilerFileCapture(1, 1, exp);
            benchmark.TriggerFire();

            float waited = 0f;
            while (!latestResult.HasValue && waited < impactTimeoutSeconds + exp.config.captureSeconds + 5f)
            {
                yield return null;
                waited += Time.unscaledDeltaTime;
            }

            StopProfilerFileCapture();
            captureKeyProfilerRawFiles = previousCaptureFlag;
            benchmark.RunCompleted -= HandleRunCompleted;
            RestorePhysicsGlobals();
            running = false;

            if (latestResult.HasValue)
            {
                Debug.Log("SiegeExperimentRunner | COMPLETED single Baseline Profiler capture (001_Baseline_Default_T1.raw). CSV untouched.", this);
            }
            else
            {
                Debug.LogWarning("SiegeExperimentRunner | Single Baseline Profiler capture timed out (no wall hit?).", this);
            }
        }

        private void HandleRunCompleted(SiegeRunResult result)
        {
            latestResult = result;
        }

        private void RestorePhysicsGlobals()
        {
            Time.fixedDeltaTime = originalFixedTimestep;
            Physics.defaultSolverIterations = originalSolverIterations;
            Physics.defaultSolverVelocityIterations = originalSolverVelocityIterations;
        }

        private void AddCase(
            string group,
            string label,
            SiegeRunConfig config,
            float? fixedTimestep = null,
            int? solverIterations = null,
            int? solverVelocityIterations = null,
            bool saveProfiler = false)
        {
            if (captureSecondsOverride > 0f)
            {
                config.captureSeconds = captureSecondsOverride;
            }

            queue.Add(new ExperimentCase
            {
                group = group,
                levelLabel = label,
                config = config,
                fixedTimestep = fixedTimestep ?? originalFixedTimestep,
                solverIterations = solverIterations ?? originalSolverIterations,
                solverVelocityIterations = solverVelocityIterations ?? originalSolverVelocityIterations,
                saveProfilerCapture = saveProfiler
            });
        }

        private void BuildExperimentQueue()
        {
            queue.Clear();
            var baseline = benchmark.GetCurrentConfig();
            baseline.reportSleepingFragments = true;

            // 0. Baseline
            AddCase("Baseline", "Default", baseline, saveProfiler: true);

            // 1. Wall Scale (Total Blocks)
            var c = baseline; c.columns = 40; c.rows = 12; c.depthLayers = 4;
            AddCase("WallScale", "Low_1920", c);
            AddCase("WallScale", $"Default_{baseline.columns * baseline.rows * baseline.depthLayers}", baseline);
            c = baseline; c.columns = 96; c.rows = 28; c.depthLayers = 8;
            AddCase("WallScale", "High_21504", c, saveProfiler: true);

            // 2. Buttress Count
            c = baseline; c.buttressCount = 0;
            AddCase("ButtressCount", "Low_0", c);
            AddCase("ButtressCount", "Default_2", baseline);
            c = baseline; c.buttressCount = 4;
            AddCase("ButtressCount", "High_4", c);

            // 3. Brick Mass
            c = baseline; c.brickMass = baseline.brickMass * 0.5f;
            AddCase("BrickMass", $"Low_{c.brickMass:F2}", c);
            AddCase("BrickMass", $"Default_{baseline.brickMass:F2}", baseline);
            c = baseline; c.brickMass = baseline.brickMass * 5f;
            AddCase("BrickMass", $"High_{c.brickMass:F2}", c);

            // 4. Brick Friction (Dynamic / Static)
            c = baseline; c.brickDynamicFriction = 0.20f; c.brickStaticFriction = 0.25f;
            AddCase("BrickFriction", "Low_0.20_0.25", c);
            AddCase("BrickFriction", $"Default_{baseline.brickDynamicFriction:F2}_{baseline.brickStaticFriction:F2}", baseline);
            c = baseline; c.brickDynamicFriction = 1.00f; c.brickStaticFriction = 1.00f;
            AddCase("BrickFriction", "High_1.00_1.00", c);

            // 5. Brick Sleep Threshold
            c = baseline; c.brickSleepThreshold = 0.001f;
            AddCase("SleepThreshold", "Low_0.001", c);
            AddCase("SleepThreshold", $"Default_{baseline.brickSleepThreshold:F3}", baseline);
            c = baseline; c.brickSleepThreshold = 0.050f;
            AddCase("SleepThreshold", "High_0.050", c);

            // 6. Brick Collider Mode (Proposal #6)
            AddCase("BrickCollider", "Default_SingleBox", baseline);
            c = baseline; c.brickColliderMode = BrickColliderMode.CompoundBox; c.compoundColliderParts = 2;
            AddCase("BrickCollider", "Mid_CompoundBox_2", c);
            c = baseline; c.brickColliderMode = BrickColliderMode.CompoundBox; c.compoundColliderParts = 4;
            AddCase("BrickCollider", "High_CompoundBox_4", c, saveProfiler: true);

            // 7. Brick Interpolation
            AddCase("BrickInterpolation", "Default_None", baseline);
            c = baseline; c.brickInterpolation = RigidbodyInterpolation.Interpolate;
            AddCase("BrickInterpolation", "Interpolate", c);

            // 8. Stagger Brick Rows
            c = baseline; c.staggerBrickRows = false;
            AddCase("StaggerRows", "Off", c);
            AddCase("StaggerRows", "On", baseline);

            // 9. Cannonball Diameter
            c = baseline; c.cannonballDiameter = Mathf.Max(0.2f, baseline.cannonballDiameter * 0.5f);
            AddCase("CannonballDiameter", $"Low_{c.cannonballDiameter:F2}", c);
            AddCase("CannonballDiameter", $"Default_{baseline.cannonballDiameter:F2}", baseline);
            c = baseline; c.cannonballDiameter = baseline.cannonballDiameter * 1.5f;
            AddCase("CannonballDiameter", $"High_{c.cannonballDiameter:F2}", c);

            // 10. Cannonball Mass
            c = baseline; c.cannonballMass = Mathf.Max(0.5f, baseline.cannonballMass * 0.25f);
            AddCase("CannonballMass", $"Low_{c.cannonballMass:F1}", c);
            AddCase("CannonballMass", $"Default_{baseline.cannonballMass:F1}", baseline);
            c = baseline; c.cannonballMass = baseline.cannonballMass * 5f;
            AddCase("CannonballMass", $"High_{c.cannonballMass:F1}", c);

            // 11. Cannonball Speed
            c = baseline; c.cannonballSpeed = Mathf.Max(10f, baseline.cannonballSpeed * 0.5f);
            AddCase("CannonballSpeed", $"Low_{c.cannonballSpeed:F0}", c);
            AddCase("CannonballSpeed", $"Default_{baseline.cannonballSpeed:F0}", baseline);
            c = baseline; c.cannonballSpeed = baseline.cannonballSpeed * 2f;
            AddCase("CannonballSpeed", $"High_{c.cannonballSpeed:F0}", c);

            // 12. Projectile Collider Mode
            AddCase("ProjectileCollider", "Default_Sphere", baseline);
            c = baseline; c.projectileColliderMode = ProjectileColliderMode.ConvexMesh;
            AddCase("ProjectileCollider", "ConvexMesh", c);

            // 13. Projectile Collision Detection Mode (Proposal #7)
            c = baseline; c.projectileCollisionMode = CollisionDetectionMode.Discrete;
            AddCase("CollisionDetection", "Discrete", c);
            c = baseline; c.projectileCollisionMode = CollisionDetectionMode.Continuous;
            AddCase("CollisionDetection", "Continuous", c);
            AddCase("CollisionDetection", "ContinuousDynamic", baseline);

            // 14. Projectiles Per Volley (Proposal #4)
            AddCase("ProjectilesPerVolley", "Low_1", baseline);
            c = baseline; c.projectilesPerVolley = 5;
            AddCase("ProjectilesPerVolley", "Mid_5", c);
            c = baseline; c.projectilesPerVolley = 10;
            AddCase("ProjectilesPerVolley", "High_10", c, saveProfiler: true);

            // 15. Volley Interval with 3 volleys (Proposal #5)
            c = baseline; c.volleyCount = 3; c.volleyInterval = 0.5f;
            AddCase("VolleyInterval", "Fast_0.5s", c);
            c = baseline; c.volleyCount = 3; c.volleyInterval = 1.0f;
            AddCase("VolleyInterval", "Default_1.0s", c);
            c = baseline; c.volleyCount = 3; c.volleyInterval = 2.0f;
            AddCase("VolleyInterval", "Slow_2.0s", c);

            // 16. Fixed Timestep (Proposal #8)
            AddCase("FixedTimestep", "Low_0.01s", baseline, fixedTimestep: 0.01f, saveProfiler: true);
            AddCase("FixedTimestep", "Default_0.02s", baseline, fixedTimestep: 0.02f);
            AddCase("FixedTimestep", "High_0.04s", baseline, fixedTimestep: 0.04f);

            // 17. Solver Iterations (Proposal #9)
            AddCase("SolverIterations", "Low_3_1", baseline, solverIterations: 3, solverVelocityIterations: 1);
            AddCase("SolverIterations", "Default_6_1", baseline, solverIterations: 6, solverVelocityIterations: 1);
            AddCase("SolverIterations", "High_12_4", baseline, solverIterations: 12, solverVelocityIterations: 4);

            // 18. Prevent Sleeping After Impact (Proposal #10)
            AddCase("PreventSleeping", "Default_False", baseline);
            c = baseline; c.preventSleepingAfterImpact = true;
            AddCase("PreventSleeping", "True", c, saveProfiler: true);
        }

        private string GetExperimentsDirectory()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string dir = Path.Combine(projectRoot, "Experiments");
            Directory.CreateDirectory(dir);
            return dir;
        }

        private void InitializeCsv()
        {
            string dir = GetExperimentsDirectory();
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            csvPath = Path.Combine(dir, $"siege_experiment_results_{timestamp}.csv");

            const string header =
                "RunIndex,TrialIndex,ExperimentGroup,LevelLabel,TotalBlocks,Columns,Rows,DepthLayers,StaggerRows," +
                "AnchorBottom,Buttresses,BrickMass,DynamicFriction,StaticFriction,Bounciness," +
                "BrickCollider,CompoundParts,BrickInterpolation,SleepThreshold,BallCollider," +
                "BallCollisionMode,BallDiameter,BallMass,BallSpeed,ProjectilesPerVolley," +
                "VolleyCount,VolleyInterval,FixedTimestep,SolverIterations,SolverVelocityIterations," +
                "PreventSleeping,WallHits,TotalShots,Frames,CapturedSeconds,MeanFrameMs,P95FrameMs," +
                "MeanFps,AvgPhysicsMs,P95PhysicsMs,AvgMainThreadMs,AvgGcBytes," +
                "SleepingBricks,DynamicBricks,AwakeBricks";

            File.WriteAllText(csvPath, header + Environment.NewLine, Encoding.UTF8);
            int totalRuns = queue.Count * Mathf.Clamp(repetitions, 1, 5);
            Debug.Log($"SiegeExperimentRunner | Writing {totalRuns} runs ({queue.Count} cases x {repetitions} trials) to: {csvPath}", this);
        }

        private void AppendCsvRow(int runIndex, int trialIndex, ExperimentCase exp, SiegeRunResult r)
        {
            var inv = CultureInfo.InvariantCulture;
            var cfg = r.config;
            string row = string.Join(",",
                runIndex.ToString(inv),
                trialIndex.ToString(inv),
                exp.group,
                exp.levelLabel,
                r.totalBlocks.ToString(inv),
                cfg.columns.ToString(inv),
                cfg.rows.ToString(inv),
                cfg.depthLayers.ToString(inv),
                cfg.staggerBrickRows.ToString(inv),
                cfg.anchorBottomRow.ToString(inv),
                cfg.buttressCount.ToString(inv),
                cfg.brickMass.ToString("F3", inv),
                cfg.brickDynamicFriction.ToString("F3", inv),
                cfg.brickStaticFriction.ToString("F3", inv),
                cfg.brickBounciness.ToString("F3", inv),
                cfg.brickColliderMode.ToString(),
                cfg.compoundColliderParts.ToString(inv),
                cfg.brickInterpolation.ToString(),
                cfg.brickSleepThreshold.ToString("F4", inv),
                cfg.projectileColliderMode.ToString(),
                cfg.projectileCollisionMode.ToString(),
                cfg.cannonballDiameter.ToString("F3", inv),
                cfg.cannonballMass.ToString("F3", inv),
                cfg.cannonballSpeed.ToString("F3", inv),
                cfg.projectilesPerVolley.ToString(inv),
                cfg.volleyCount.ToString(inv),
                cfg.volleyInterval.ToString("F3", inv),
                r.fixedTimestep.ToString("F4", inv),
                r.solverIterations.ToString(inv),
                r.solverVelocityIterations.ToString(inv),
                cfg.preventSleepingAfterImpact.ToString(inv),
                r.wallHits.ToString(inv),
                r.totalShots.ToString(inv),
                r.sampleCount.ToString(inv),
                r.capturedSeconds.ToString("F3", inv),
                r.meanFrameMs.ToString("F3", inv),
                r.p95FrameMs.ToString("F3", inv),
                r.meanFps.ToString("F2", inv),
                r.avgPhysicsMs.ToString("F3", inv),
                r.p95PhysicsMs.ToString("F3", inv),
                r.avgMainThreadMs.ToString("F3", inv),
                r.avgGcBytes.ToString("F1", inv),
                r.sleepingBricks.ToString(inv),
                r.dynamicBricks.ToString(inv),
                r.awakeBricks.ToString(inv));

            File.AppendAllText(csvPath, row + Environment.NewLine, Encoding.UTF8);
        }

        private void StartProfilerFileCapture(int runIndex, int trialIndex, ExperimentCase exp)
        {
            if (!captureKeyProfilerRawFiles || !exp.saveProfilerCapture || trialIndex != 1)
            {
                return;
            }

            string dir = Path.Combine(GetExperimentsDirectory(), "ProfilerCaptures");
            Directory.CreateDirectory(dir);
            string safeName = $"{runIndex:D3}_{exp.group}_{exp.levelLabel}_T{trialIndex}".Replace(' ', '_');
            string path = Path.Combine(dir, safeName + ".raw");

            previousProfilerEnabled = Profiler.enabled;
            previousBinaryLog = Profiler.enableBinaryLog;
            previousLogFile = Profiler.logFile;

            Profiler.logFile = path;
            Profiler.enableBinaryLog = true;
            Profiler.enabled = true;
            Debug.Log($"SiegeExperimentRunner | Recording Profiler capture: {path}", this);
        }

        private void StopProfilerFileCapture()
        {
            if (!captureKeyProfilerRawFiles || !Profiler.enableBinaryLog)
            {
                return;
            }

            Profiler.enabled = previousProfilerEnabled;
            Profiler.enableBinaryLog = previousBinaryLog;
            Profiler.logFile = previousLogFile;
        }

        private IEnumerator RunSuiteCoroutine()
        {
            running = true;
            int totalTrials = Mathf.Clamp(repetitions, 1, 5);
            int totalRuns = queue.Count * totalTrials;
            int globalRunIndex = 0;

            for (int index = 0; index < queue.Count; index++)
            {
                var exp = queue[index];

                for (int trial = 1; trial <= totalTrials; trial++)
                {
                    globalRunIndex++;
                    Debug.Log($"SiegeExperimentRunner | [{globalRunIndex}/{totalRuns}] {exp.group} -> {exp.levelLabel} (Trial {trial}/{totalTrials})", this);

                    Time.fixedDeltaTime = exp.fixedTimestep;
                    Physics.defaultSolverIterations = exp.solverIterations;
                    Physics.defaultSolverVelocityIterations = exp.solverVelocityIterations;

                    latestResult = null;
                    benchmark.ApplyConfigAndRebuild(exp.config);
                    yield return new WaitForSecondsRealtime(settleBeforeFireSeconds);

                    StartProfilerFileCapture(globalRunIndex, trial, exp);
                    benchmark.TriggerFire();

                    float waited = 0f;
                    while (!latestResult.HasValue && waited < impactTimeoutSeconds + exp.config.captureSeconds + 5f)
                    {
                        yield return null;
                        waited += Time.unscaledDeltaTime;
                    }

                    StopProfilerFileCapture();

                    if (latestResult.HasValue)
                    {
                        AppendCsvRow(globalRunIndex, trial, exp, latestResult.Value);
                    }
                    else
                    {
                        Debug.LogWarning($"SiegeExperimentRunner | Run timed out (no wall hit?): {exp.group} / {exp.levelLabel} (Trial {trial})", this);
                    }

                    yield return new WaitForSecondsRealtime(waitBetweenRunsSeconds);
                }
            }

            RestorePhysicsGlobals();
            running = false;
            Debug.Log($"SiegeExperimentRunner | COMPLETED {globalRunIndex} runs. CSV saved at: {csvPath}", this);
        }
    }
}
