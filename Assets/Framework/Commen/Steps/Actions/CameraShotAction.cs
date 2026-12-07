using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace Framework.Common.Steps.Actions
{
    /// <summary>机位动作槽：该步激活自己的虚拟相机，其余机位停用（单活跃机位，Brain 用 Cut 硬切）。</summary>
    /// <remarks>WHY 用 SetActive 而不是 Priority / Blend：参考工程 `CamController` 把 Brain 强制 Cut(0s) 后靠机位开关切换
    /// （VRF `StructureRoomDynamicMgr:191-205`）；本工程沿用「同一时刻只有一台机位活跃」，因此不需要任何混合与优先级裁决。</remarks>
    public sealed class CameraShotAction : IStepAction
    {
        private readonly CinemachineCamera _shot;
        private readonly CinemachineCamera[] _all;
        private readonly Dictionary<CinemachineCamera, bool> _initial = new Dictionary<CinemachineCamera, bool>();

        /// <summary>构造：捕获全部机位的初始启用状态（回滚快照）。</summary>
        public CameraShotAction(CinemachineCamera shot, CinemachineCamera[] all)
        {
            _shot = shot;
            _all = all ?? new CinemachineCamera[0];

            for (int i = 0; i < _all.Length; i++)
            {
                if (_all[i] != null && !_initial.ContainsKey(_all[i]))
                    _initial.Add(_all[i], _all[i].gameObject.activeSelf);
            }

            if (_shot != null && !_initial.ContainsKey(_shot))
                _initial.Add(_shot, _shot.gameObject.activeSelf);
        }

        /// <summary>进入该步：只启用本步机位。</summary>
        public void Prepare()
        {
            Apply();
        }

        /// <summary>离开该步：机位保持不变（镜头留在这里，直到下一步接管）。</summary>
        public void Complete()
        {
        }

        /// <summary>该步结束后的态：本步机位活跃。</summary>
        public void ApplyFinalState()
        {
            Apply();
        }

        /// <summary>回到初始启用状态。</summary>
        public void RestoreInitial()
        {
            foreach (KeyValuePair<CinemachineCamera, bool> pair in _initial)
            {
                if (pair.Key != null)
                    pair.Key.gameObject.SetActive(pair.Value);
            }
        }

        private void Apply()
        {
            if (_shot == null)
                return;

            for (int i = 0; i < _all.Length; i++)
            {
                if (_all[i] != null && _all[i] != _shot)
                    _all[i].gameObject.SetActive(false);
            }

            _shot.gameObject.SetActive(true);
        }
    }
}
