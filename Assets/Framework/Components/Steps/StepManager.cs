using System.Collections.Generic;
using UnityEngine;

namespace Framework.Components.Steps
{
    public class StepManager : MonoBehaviour
    {
        [SerializeField] List<ProcessingHandler> processings;
        [SerializeField] List<StepHandler> steps;
        [SerializeField] int currentProcessingIndex;
        [SerializeField] int currentStepIndex;
        [SerializeField] float delayTime = 0.5f;
    }
}