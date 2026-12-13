#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace DebugTools
{
    /// <summary>
    /// Live performance readout: FPS and frame-time graph, CPU / GPU frame timings, render counters,
    /// memory, and a per-frame summary of the main player-loop phases.
    ///
    /// Nothing is measured unless this tab is visible: profiler recorders are created in
    /// <see cref="OnShow"/> and disposed in <see cref="OnHide"/> (closing the panel hides the tab),
    /// and frame sampling only happens in <see cref="Tick"/>, which the panel calls for the visible
    /// tab only. Render counters and markers exist in the Editor and development builds - the only
    /// builds this tool is compiled into.
    /// </summary>
    public class PerformanceTab : DebugTab
    {
        public override string Title => "Perf";

        private const int HISTORY = 180;
        private const float REFRESH_INTERVAL = 0.5f;
        private const int SAMPLE_CAPACITY = 30;

        private enum Unit { Count, Bytes, Nanoseconds }

        private class Stat
        {
            public string Label;
            public Unit Unit;
            public ProfilerRecorder Recorder;
            public double Value;
        }

        private readonly List<Stat> _render = new();
        private readonly List<Stat> _memory = new();
        private readonly List<Stat> _phases = new();

        private readonly float[] _frameMs = new float[HISTORY];
        private readonly float[] _sortBuffer = new float[HISTORY];
        private int _frameHead;
        private int _frameCount;
        private float _refreshTimer;

        private readonly FrameTiming[] _timings = new FrameTiming[1];

        // Displayed (refreshed every REFRESH_INTERVAL so the numbers are readable).
        private float _fps, _avgMs, _worstMs, _lowFps;
        private double _cpuMainMs, _cpuRenderMs, _gpuMs;
        private bool _hasFrameTimings;

        public override void OnShow()
        {
            _frameHead = 0;
            _frameCount = 0;
            _refreshTimer = 0f;

            Add(_render, "Draw calls", ProfilerCategory.Render, "Draw Calls Count", Unit.Count);
            Add(_render, "Batches", ProfilerCategory.Render, "Batches Count", Unit.Count);
            Add(_render, "SetPass calls", ProfilerCategory.Render, "SetPass Calls Count", Unit.Count);
            Add(_render, "Triangles", ProfilerCategory.Render, "Triangles Count", Unit.Count);
            Add(_render, "Vertices", ProfilerCategory.Render, "Vertices Count", Unit.Count);

            Add(_memory, "Total used", ProfilerCategory.Memory, "Total Used Memory", Unit.Bytes);
            Add(_memory, "Total reserved", ProfilerCategory.Memory, "Total Reserved Memory", Unit.Bytes);
            Add(_memory, "GC used", ProfilerCategory.Memory, "GC Used Memory", Unit.Bytes);
            Add(_memory, "GC alloc / frame", ProfilerCategory.Memory, "GC Allocated In Frame", Unit.Bytes);
            Add(_memory, "System used", ProfilerCategory.Memory, "System Used Memory", Unit.Bytes);

            Add(_phases, "Whole main thread", ProfilerCategory.Internal, "Main Thread", Unit.Nanoseconds);
            Add(_phases, "Scripts Update", ProfilerCategory.Scripts, "Update.ScriptRunBehaviourUpdate", Unit.Nanoseconds);
            Add(_phases, "Scripts LateUpdate", ProfilerCategory.Scripts, "PreLateUpdate.ScriptRunBehaviourLateUpdate", Unit.Nanoseconds);
            Add(_phases, "Coroutines", ProfilerCategory.Scripts, "Update.ScriptRunDelayedDynamicFrameRate", Unit.Nanoseconds);
            Add(_phases, "Scripts FixedUpdate", ProfilerCategory.Scripts, "FixedUpdate.ScriptRunBehaviourFixedUpdate", Unit.Nanoseconds);
            Add(_phases, "Physics 2D", ProfilerCategory.Physics, "FixedUpdate.Physics2DFixedUpdate", Unit.Nanoseconds);
            Add(_phases, "Animation", ProfilerCategory.Animation, "PreLateUpdate.DirectorUpdateAnimationBegin", Unit.Nanoseconds);
            Add(_phases, "UI canvases", ProfilerCategory.Gui, "PostLateUpdate.PlayerUpdateCanvases", Unit.Nanoseconds);
            Add(_phases, "URP main camera", ProfilerCategory.Render, "UniversalRenderPipeline.RenderSingleCameraInternal: Main Camera", Unit.Nanoseconds);
            Add(_phases, "Wait for GPU / present", ProfilerCategory.Render, "Gfx.WaitForPresentOnGfxThread", Unit.Nanoseconds);
            Add(_phases, "GC collect", ProfilerCategory.Memory, "GC.Collect", Unit.Nanoseconds);
        }

        public override void OnHide()
        {
            Dispose(_render);
            Dispose(_memory);
            Dispose(_phases);
        }

        public override void Tick()
        {
            _frameMs[_frameHead] = Time.unscaledDeltaTime * 1000f;
            _frameHead = (_frameHead + 1) % HISTORY;
            _frameCount = Mathf.Min(_frameCount + 1, HISTORY);

            FrameTimingManager.CaptureFrameTimings();

            _refreshTimer -= Time.unscaledDeltaTime;
            if (_refreshTimer > 0f)
                return;
            _refreshTimer = REFRESH_INTERVAL;
            Refresh();
        }

        private void Refresh()
        {
            // FPS stats over the history window.
            float sum = 0f, worst = 0f;
            for (int i = 0; i < _frameCount; i++)
            {
                float ms = _frameMs[i];
                sum += ms;
                if (ms > worst) worst = ms;
            }
            _avgMs = _frameCount > 0 ? sum / _frameCount : 0f;
            _fps = _avgMs > 0f ? 1000f / _avgMs : 0f;
            _worstMs = worst;
            _lowFps = OnePercentLowFps();

            _hasFrameTimings = FrameTimingManager.GetLatestTimings(1, _timings) > 0;
            if (_hasFrameTimings)
            {
                _cpuMainMs = _timings[0].cpuMainThreadFrameTime;
                _cpuRenderMs = _timings[0].cpuRenderThreadFrameTime;
                _gpuMs = _timings[0].gpuFrameTime;
            }

            Sample(_render);
            Sample(_memory);
            Sample(_phases);
        }

        /// <summary>FPS of the slowest 1% of frames in the window.</summary>
        private float OnePercentLowFps()
        {
            if (_frameCount == 0)
                return 0f;
            float[] sorted = _sortBuffer;
            System.Array.Copy(_frameMs, sorted, _frameCount);
            System.Array.Sort(sorted, 0, _frameCount);
            int count = Mathf.Max(1, _frameCount / 100);
            float sum = 0f;
            for (int i = _frameCount - count; i < _frameCount; i++)
                sum += sorted[i];
            float ms = sum / count;
            return ms > 0f ? 1000f / ms : 0f;
        }

        public override void Draw(DebugPanel ui)
        {
            ui.Header("Frame");
            ui.KeyValue("FPS", $"{_fps:0.0}  (1% low {_lowFps:0.0})");
            ui.KeyValue("Frame time", $"{_avgMs:0.00} ms avg · {_worstMs:0.0} ms worst");
            DrawGraph(ui);

            ui.Header("CPU / GPU");
            if (_hasFrameTimings && _cpuMainMs > 0)
            {
                double frame = Mathf.Max(_avgMs, 0.01f);
                ui.KeyValue("CPU main thread", $"{_cpuMainMs:0.00} ms  ({_cpuMainMs / frame * 100:0}% of frame)");
                ui.KeyValue("CPU render thread", $"{_cpuRenderMs:0.00} ms");
                ui.KeyValue("GPU", _gpuMs > 0 ? $"{_gpuMs:0.00} ms" : "n/a");
            }
            else
            {
                ui.Hint("Frame timings unavailable. Enable Player Settings → Frame Timing Stats for device builds.");
            }
            ui.Header("Main thread phases (avg)");
            Draw(ui, _phases);

            ui.Header("Rendering");
            Draw(ui, _render);

            ui.Header("Memory");
            Draw(ui, _memory);

            ui.Header("Settings");
            ui.KeyValue("Resolution", $"{Screen.width}×{Screen.height} @ {Screen.currentResolution.refreshRateRatio.value:0} Hz");
            ui.KeyValue("Target FPS", $"{Application.targetFrameRate} · vSync {QualitySettings.vSyncCount}");
            ui.KeyValue("Quality", QualitySettings.names[QualitySettings.GetQualityLevel()]);
            ui.KeyValue("Time scale", Time.timeScale.ToString("0.##"));
            ui.BeginRow();
            foreach (int fps in new[] { 30, 60, 120, -1 })
                if (ui.Button(fps < 0 ? "Default" : fps.ToString()))
                    Application.targetFrameRate = fps;
            ui.EndRow();
            ui.Hint("Target FPS is not saved; it resets on restart.");
        }

        private void DrawGraph(DebugPanel ui)
        {
            Rect rect = ui.ReserveRect(70f);
            if (Event.current.type != EventType.Repaint || _frameCount == 0)
                return;

            const float maxMs = 50f;
            Color previous = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.5f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);

            float barWidth = rect.width / HISTORY;
            for (int i = 0; i < _frameCount; i++)
            {
                // Oldest on the left.
                int index = (_frameHead - _frameCount + i + HISTORY) % HISTORY;
                float ms = _frameMs[index];
                float h = Mathf.Min(ms / maxMs, 1f) * rect.height;
                GUI.color = ms <= 17.5f ? new Color(0.3f, 0.9f, 0.4f) : ms <= 34f ? new Color(1f, 0.8f, 0.2f) : new Color(1f, 0.3f, 0.3f);
                GUI.DrawTexture(new Rect(rect.x + i * barWidth, rect.yMax - h, Mathf.Max(1f, barWidth), h), Texture2D.whiteTexture);
            }

            // 60 / 30 fps guide lines.
            GUI.color = new Color(1f, 1f, 1f, 0.35f);
            foreach (float guide in new[] { 16.67f, 33.33f })
                GUI.DrawTexture(new Rect(rect.x, rect.yMax - guide / maxMs * rect.height, rect.width, 1f), Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private static void Draw(DebugPanel ui, List<Stat> stats)
        {
            foreach (Stat stat in stats)
                ui.KeyValue(stat.Label, stat.Recorder.Valid ? Format(stat) : "n/a");
        }

        private static string Format(Stat stat)
        {
            return stat.Unit switch
            {
                Unit.Bytes       => stat.Value >= 1 << 20 ? $"{stat.Value / (1 << 20):0.0} MB" : $"{stat.Value / 1024:0.0} KB",
                Unit.Nanoseconds => $"{stat.Value * 1e-6:0.00} ms",
                _                => stat.Value >= 10000 ? $"{stat.Value / 1000:0.0}k" : $"{stat.Value:0}",
            };
        }

        private static void Add(List<Stat> list, string label, ProfilerCategory category, string name, Unit unit)
        {
            list.Add(new Stat
            {
                Label = label,
                Unit = unit,
                Recorder = ProfilerRecorder.StartNew(category, name, SAMPLE_CAPACITY),
            });
        }

        /// <summary>Averages the recorder's buffered per-frame samples.</summary>
        private static void Sample(List<Stat> stats)
        {
            foreach (Stat stat in stats)
            {
                ProfilerRecorder recorder = stat.Recorder;
                if (!recorder.Valid)
                    continue;

                int count = recorder.Count;
                if (count == 0)
                {
                    stat.Value = recorder.LastValue;
                    continue;
                }

                double sum = 0;
                for (int i = 0; i < count; i++)
                    sum += recorder.GetSample(i).Value;
                stat.Value = sum / count;
            }
        }

        private static void Dispose(List<Stat> stats)
        {
            foreach (Stat stat in stats)
                stat.Recorder.Dispose();
            stats.Clear();
        }
    }
}
#endif
