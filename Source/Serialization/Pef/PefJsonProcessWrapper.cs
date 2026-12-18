using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using VRBuilder.Core.Configuration.Modes;
using VRBuilder.Core.EntityOwners;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The process wrapper of a v4 JSON file, as the V5 import reads it (plan task 5.2). The V4 serializer keeps its own wrapper private, so the
    /// binder of the V5 import maps the wrapper's type name to this class. <see cref="GetProcess"/> makes the same fix-ups as the V4 wrapper: the
    /// transition targets and the steps of the sub-chapters are resolved from the step references the file gives.
    /// </summary>
    internal class PefJsonProcessWrapper
    {
        /// <summary>
        /// The sub-chapters of the file, in the order the V4 serializer gave them.
        /// </summary>
        public List<IChapter> SubChapters { get; set; } = new List<IChapter>();

        /// <summary>
        /// The steps of the file, including those of sub-chapters.
        /// </summary>
        public List<IStep> Steps { get; set; } = new List<IStep>();

        /// <summary>
        /// The process of the file.
        /// </summary>
        public IProcess Process { get; set; }

        /// <summary>
        /// Resolves the step references and returns the process.
        /// </summary>
        public IProcess GetProcess()
        {
            foreach (IStep step in Steps)
            {
                foreach (ITransition transition in step.Data.Transitions.Data.Transitions)
                {
                    if (transition.Data.TargetStepReference.Entity != null && transition.Data.TargetStepReference.Entity is not PefJsonStepReference)
                    {
                        continue;
                    }

                    Guid targetId = transition.Data.TargetStepReference.Id;
                    IStep target = Steps.FirstOrDefault(candidate => candidate.Id == targetId);
                    if (target != null)
                    {
                        transition.Data.TargetStepReference.Set(target);
                    }
                    else
                    {
                        transition.Data.TargetStepReference.Set(targetId);
                    }
                }
            }

            foreach (IChapter subChapter in SubChapters)
            {
                var steps = new List<IStep>();

                foreach (IStep stepRef in subChapter.Data.Steps)
                {
                    IStep step = Steps.FirstOrDefault(candidate => candidate.StepMetadata.Guid == stepRef.StepMetadata.Guid);
                    steps.Add(step);

                    if (subChapter.Data.FirstStep != null && subChapter.Data.FirstStep.StepMetadata.Guid == stepRef.StepMetadata.Guid)
                    {
                        subChapter.Data.FirstStep = step;
                    }
                }

                subChapter.Data.Steps = steps;
            }

            return Process;
        }
    }

    /// <summary>
    /// The process wrapper of a v2 or v3 JSON file. Those versions hold every step in one list and name a transition's target by its position in that
    /// list (<see cref="PefJsonLegacyStepReference.PositionIndex"/>), as the V2 and V3 serializers write it.
    /// </summary>
    internal class PefJsonLegacyWrapper
    {
        /// <summary>
        /// The steps of the file, in the order of their position indices.
        /// </summary>
        public List<IStep> Steps { get; set; } = new List<IStep>();

        /// <summary>
        /// The process of the file.
        /// </summary>
        public IProcess Process { get; set; }

        /// <summary>
        /// Resolves the transition targets from their position indices and returns the process.
        /// </summary>
        public IProcess GetProcess()
        {
            foreach (IStep step in Steps)
            {
                foreach (ITransition transition in step.Data.Transitions.Data.Transitions)
                {
                    if (transition.Data.TargetStepReference.Entity is PefJsonLegacyStepReference reference)
                    {
                        bool inRange = reference.PositionIndex >= 0 && reference.PositionIndex < Steps.Count;
                        transition.Data.TargetStepReference.Set(inRange ? Steps[reference.PositionIndex] : null);
                    }
                }
            }

            return Process;
        }
    }

    /// <summary>
    /// A step as the v4 JSON file gives it inside a transition or a sub-chapter: its metadata only. It is replaced by the real step in
    /// <see cref="PefJsonProcessWrapper.GetProcess"/>. Same members as the V4 serializer's step reference.
    /// </summary>
    internal class PefJsonStepReference : IStep
    {
        /// <inheritdoc />
        IData IDataOwner.Data => null;

        /// <inheritdoc />
        IStepData IDataOwner<IStepData>.Data => null;

        /// <inheritdoc />
        public ILifeCycle LifeCycle { get; } = null;

        /// <inheritdoc />
        [JsonIgnore]
        public Guid Id => StepMetadata?.Guid ?? Guid.Empty;

        /// <inheritdoc />
        public StepMetadata StepMetadata { get; set; }

        /// <inheritdoc />
        [JsonIgnore]
        public IEntity Parent { get; set; }

        /// <inheritdoc />
        public void RegenerateId()
        {
            throw new NotImplementedException();
        }

        /// <inheritdoc />
        public IStageProcess GetActivatingProcess()
        {
            throw new NotImplementedException();
        }

        /// <inheritdoc />
        public IStageProcess GetActiveProcess()
        {
            throw new NotImplementedException();
        }

        /// <inheritdoc />
        public IStageProcess GetDeactivatingProcess()
        {
            throw new NotImplementedException();
        }

        /// <inheritdoc />
        public void Configure(IMode mode)
        {
            throw new NotImplementedException();
        }

        /// <inheritdoc />
        public void Update()
        {
            throw new NotImplementedException();
        }

        /// <inheritdoc />
        public IStageProcess GetAbortingProcess()
        {
            throw new NotImplementedException();
        }
    }

    /// <summary>
    /// A transition target of a v2 or v3 file: a position in the wrapper's step list, or -1 for no target.
    /// </summary>
    internal class PefJsonLegacyStepReference : PefJsonStepReference
    {
        /// <summary>
        /// The position of the target in the wrapper's step list, or -1.
        /// </summary>
        public int PositionIndex { get; set; } = -1;
    }
}
