using System.Collections.Generic;
using Framework.Models;
using UnityEngine;

namespace Framework.Components.Steps
{
    public class ProcessingHandler : MonoBehaviour
    {
        [SerializeField] string processingName;
        [SerializeField] string processingDesc;
        [SerializeField] List<StepHandler> steps;
    }
}