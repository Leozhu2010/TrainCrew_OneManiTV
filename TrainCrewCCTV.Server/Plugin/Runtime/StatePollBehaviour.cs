using System;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace TrainCrewCCTV.Server.Plugin.Runtime
{
    /// <summary>Samples the isolated game adapter on Unity's main thread.</summary>
    public sealed class StatePollBehaviour : MonoBehaviour
    {
        internal static TrainCrewCCTVPlugin? Plugin;
        private TrainCrewCCTVPlugin? _plugin;
        private float _nextSample;
        static StatePollBehaviour() => ClassInjector.RegisterTypeInIl2Cpp<StatePollBehaviour>();
        public StatePollBehaviour(IntPtr ptr) : base(ptr) { _plugin = Plugin; }
        private void Update()
        {
            if (_plugin == null) _plugin = Plugin;
            if (_plugin == null || Time.unscaledTime < _nextSample) return;
            _nextSample = Time.unscaledTime + 0.25f;
            _plugin.PollState();
        }
    }
}
