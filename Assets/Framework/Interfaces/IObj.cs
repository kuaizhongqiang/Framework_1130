using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Framework.Interfaces
{
    public interface IObj
    {
        string objType { get; }
        void Register();
        void Unregister();
        void SetInteractable(bool interactable);
        void HighlightInit(string profileName = "Highlight");
        void OnMoEnter(bool isEnter);
        void OnMoClick(bool isRightClick = false);
        void OnMoDown(bool isDown,bool isRightDown = false);
        void OnMoDoubleClick();
        void OnMoMove(Vector2 deltaMousePos);
    }
}
