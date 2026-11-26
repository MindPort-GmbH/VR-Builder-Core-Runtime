// Copyright (c) 2013-2019 Innoactive GmbH
// Licensed under the Apache License, Version 2.0
// Modifications copyright (c) 2021-2026 MindPort GmbH

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using UnityEngine;
using VRBuilder.Core.Attributes;
using VRBuilder.Core.Behaviors;
using VRBuilder.Core.Conditions;
using VRBuilder.Core.Configuration;
using VRBuilder.Core.Configuration.Modes;
using VRBuilder.Core.EntityOwners;
using VRBuilder.Core.EntityOwners.FoldedEntityCollection;
using VRBuilder.Core.EntityOwners.ParallelEntityCollection;
using VRBuilder.Core.Properties;
using VRBuilder.Core.RestrictiveEnvironment;
using VRBuilder.Core.SceneObjects;
using VRBuilder.Core.Utils.Logging;
using VRBuilder.Core.Utils;
using VRBuilder.Unity;

namespace VRBuilder.Core
{
    /// <summary>
    /// An implementation of <see cref="IStep"/> interface.
    /// </summary>
    [DataContract(IsReference = true)]
    public class Step : Entity<Step.EntityData>, IStep
    {
        public class EntityData : EntityCollectionData<IStepChild>, IStepData, ILockableStepData
        {
            ///<inheritdoc />
            [DataMember]
            [DrawingPriority(0)]
            [HideInProcessInspector]
            public string Name { get; set; }

            ///<inheritdoc />
            [DataMember]
            [DrawingPriority(1)]
            [UsesSpecificProcessDrawer("MultiLineStringDrawer")]
            public string Description { get; set; }

            ///<inheritdoc />
            [DataMember]
            [HideInProcessInspector]
            public IBehaviorCollection Behaviors { get; set; }

            ///<inheritdoc />
            [DataMember]
            [HideInProcessInspector]
            public ITransitionCollection Transitions { get; set; }

            ///<inheritdoc />
            public override IEnumerable<IStepChild> GetChildren()
            {
                return new List<IStepChild>
                {
                    Behaviors,
                    Transitions
                };
            }

            /// <inheritdoc />
            public void SetName(string name)
            {
                Name = name;
            }

            ///<inheritdoc />
            [IgnoreDataMember]
            public IStepChild Current { get; set; }

            ///<inheritdoc />
            public IMode Mode { get; set; }

            ///<inheritdoc />
            [DataMember]
            [HideInProcessInspector]
            public IEnumerable<LockablePropertyReference> ToUnlock { get; set; } = new List<LockablePropertyReference>();

            [DataMember]
            [HideInProcessInspector]
            public IDictionary<Guid, IEnumerable<Type>> GroupsToUnlock { get; set; } = new Dictionary<Guid, IEnumerable<Type>>();

            /// <inheritdoc />
            IEntity IEntitySequenceData.Current => Current;

            public EntityData()
            {
            }
        }

        public override void Configure(IMode mode)
        {
#if UNITY_EDITOR
            try
            {
#endif
                base.Configure(mode);
#if UNITY_EDITOR
            }
            catch (Exception e)
            {
                string fullPath = EntityPathUtils.BuildRichTextEntityPath(this);
                Debug.LogError($"Configure failed at {fullPath}\nException: {e.Message}");
                Debug.LogException(e);
            }
#endif
        }

        private class UnlockProcess : StageProcess<EntityData>
        {
            private readonly IEnumerable<LockablePropertyData> toUnlock;

            public UnlockProcess(EntityData data) : base(data)
            {
                toUnlock = Data.ToUnlock.Select(reference => new LockablePropertyData(reference.GetProperty())).ToList();

                foreach (Guid tag in Data.GroupsToUnlock.Keys)
                {
                    foreach (ISceneObject sceneObject in RuntimeConfigurator.Configuration.SceneObjectRegistry.GetObjects(tag))
                    {
                        toUnlock = toUnlock.Union(sceneObject.Properties.Where(property => Data.GroupsToUnlock[tag].Contains(property.GetType())).Select(property => new LockablePropertyData(property as LockableProperty))).ToList();
                    }
                }
            }

            ///<inheritdoc />
            public override void Start()
            {
                RuntimeConfigurator.Configuration.StepLockHandling.Unlock(Data, toUnlock);
            }

            ///<inheritdoc />
            public override IEnumerator Update()
            {
                yield return null;
            }

            ///<inheritdoc />
            public override void End()
            {
            }

            ///<inheritdoc />
            public override void FastForward()
            {
            }
        }

        private class LockProcess : StageProcess<EntityData>
        {
            private readonly IEnumerable<LockablePropertyData> toUnlock;

            public LockProcess(EntityData data) : base(data)
            {
                toUnlock = Data.ToUnlock.Select(reference => new LockablePropertyData(reference.GetProperty())).ToList();

                foreach (Guid tag in Data.GroupsToUnlock.Keys)
                {
                    foreach (ISceneObject sceneObject in RuntimeConfigurator.Configuration.SceneObjectRegistry.GetObjects(tag))
                    {
                        toUnlock = toUnlock.Union(sceneObject.Properties.Where(property => Data.GroupsToUnlock[tag].Contains(property.GetType())).Select(property => new LockablePropertyData(property as LockableProperty))).ToList();
                    }
                }
            }

            ///<inheritdoc />
            public override void Start()
            {
            }

            ///<inheritdoc />
            public override IEnumerator Update()
            {
                yield return null;
            }

            ///<inheritdoc />
            public override void End()
            {
                RuntimeConfigurator.Configuration.StepLockHandling.Lock(Data, toUnlock);
            }

            ///<inheritdoc />
            public override void FastForward()
            {
            }
        }

        private class ActiveProcess : StageProcess<EntityData>
        {
            private readonly IEnumerable<LockablePropertyData> toUnlock;

            public ActiveProcess(EntityData data) : base(data)
            {
            }

            ///<inheritdoc />
            public override void Start()
            {
            }

            ///<inheritdoc />
            public override IEnumerator Update()
            {
                while (HasCompletedTransition() == false)
                {
                    yield return null;
                }
            }

            private bool HasCompletedTransition()
            {
                IEntity[] transitions = RuntimeEntityGraph.GetChildren(Data.Transitions.Data);
                for (int i = 0; i < transitions.Length; i++)
                {
                    if (((ITransition)transitions[i]).IsCompleted)
                    {
                        return true;
                    }
                }

                return false;
            }

            ///<inheritdoc />
            public override void End()
            {
            }

            ///<inheritdoc />
            public override void FastForward()
            {
            }
        }

        /// <summary>
        /// The activating process of a step that holds placeholders (plan W31a, W40). On a normal activation it reports the keys once, on its
        /// first tick, and then never finishes, so the step stays in Activating and its transitions and behaviours do not run. A fast-forward
        /// is not refused (plan W40a): it runs the plain activating process, as for any step.
        /// </summary>
        private class RefusedActivatingProcess : StageProcess<EntityData>
        {
            private readonly IStageProcess plain;
            private readonly string message;

            public RefusedActivatingProcess(EntityData data, IStageProcess plain, IEnumerable<string> unknownKeys) : base(data)
            {
                this.plain = plain;
                message = "Step '" + data.Name + "' does not start: it holds behaviours or conditions of unknown types ("
                    + string.Join(", ", unknownKeys) + "). Install the types or remove them from the step.";
            }

            ///<inheritdoc />
            public override void Start()
            {
                plain.Start();
            }

            ///<inheritdoc />
            public override IEnumerator Update()
            {
                // The body runs on the first tick only. A fast-forward ends the stage before any tick, so it is not refused.
                Debug.LogError(message);
                while (true)
                {
                    yield return null;
                }
            }

            ///<inheritdoc />
            public override void End()
            {
                plain.End();
            }

            ///<inheritdoc />
            public override void FastForward()
            {
                plain.FastForward();
            }
        }

        private class AbortingProcess : InstantProcess<EntityData>
        {
            private readonly IEnumerable<LockablePropertyData> lockableProperties;

            public AbortingProcess(EntityData data) : base(data)
            {
                lockableProperties = Data.ToUnlock.Select(reference => new LockablePropertyData(reference.GetProperty())).ToList();

                foreach (Guid tag in Data.GroupsToUnlock.Keys)
                {
                    foreach (ISceneObject sceneObject in RuntimeConfigurator.Configuration.SceneObjectRegistry.GetObjects(tag))
                    {
                        lockableProperties = lockableProperties.Union(sceneObject.Properties.Where(property => Data.GroupsToUnlock[tag].Contains(property.GetType())).Select(property => new LockablePropertyData(property as LockableProperty))).ToList();
                    }
                }
            }

            public override void Start()
            {
                RuntimeConfigurator.Configuration.StepLockHandling.Lock(Data, lockableProperties);
            }
        }

        ///<inheritdoc />
        [DataMember]
        public StepMetadata StepMetadata { get; set; }

        /// <inheritdoc />
        public override void RegenerateId()
        {
            base.RegenerateId();

            if (StepMetadata != null)
            {
                StepMetadata.Guid = Id;
            }
        }

        /// <inheritdoc />
        internal override void RestoreId(Guid id)
        {
            base.RestoreId(id);

            if (StepMetadata != null)
            {
                StepMetadata.Guid = id;
            }
        }

        ///<inheritdoc />
        public override IStageProcess GetActivatingProcess()
        {
            // A step that holds a placeholder (a behaviour or condition of an unknown type) refuses to start (plan W31a, spec 10.11). Only a step
            // the mapper marked at load is searched (plan W41a): every other step takes the path it always took.
            var plain = new CompositeProcess(new FoldedActivatingProcess<IStepChild>(Data));
            if (HoldsPlaceholder)
            {
                List<string> unknownKeys = UnknownTypeKeysOf(Data);
                if (unknownKeys.Count > 0)
                {
                    return new RefusedActivatingProcess(Data, plain, unknownKeys);
                }
            }

            return plain;
        }

        /// <summary>
        /// Whether the mapper found a placeholder in this step when it loaded the process (plan W41a). It is set once at load and never saved.
        /// A placeholder cannot be added to a step later: clones of a step are made through the JSON serializer, which refuses placeholders.
        /// </summary>
        [IgnoreDataMember]
        internal bool HoldsPlaceholder { get; set; }

        /// <summary>
        /// The type keys of the placeholders a step holds: in its behaviours and in the behaviours nested in them, then in the conditions of its
        /// transitions. Chapters below a behaviour are not searched, because the steps of such a chapter refuse on their own. Each key is listed once.
        /// </summary>
        internal static List<string> UnknownTypeKeysOf(EntityData data)
        {
            var keys = new List<string>();
            if (data == null)
            {
                return keys;
            }

            var pending = new Stack<IEntity>();
            IEnumerable<IBehavior> behaviorSource = data.Behaviors?.Data?.Behaviors;
            List<IBehavior> behaviors = behaviorSource == null ? new List<IBehavior>() : behaviorSource.Where(behavior => behavior != null).ToList();
            for (int i = behaviors.Count - 1; i >= 0; i--)
            {
                pending.Push(behaviors[i]);
            }

            while (pending.Count > 0)
            {
                IEntity current = pending.Pop();
                if (current is FallbackBehavior placeholder)
                {
                    AddUnique(keys, placeholder.TypeKey);
                }

                if (current is IBehavior && current is IDataOwner owner && owner.Data is IEntityCollectionData children)
                {
                    IEnumerable<IEntity> childSource = children.GetChildren();
                    if (childSource == null)
                    {
                        continue;
                    }

                    List<IEntity> nested = childSource.Where(child => child is IBehavior).ToList();
                    for (int i = nested.Count - 1; i >= 0; i--)
                    {
                        pending.Push(nested[i]);
                    }
                }
            }

            IEnumerable<ITransition> transitions = data.Transitions?.Data?.Transitions;
            if (transitions != null)
            {
                foreach (ITransition transition in transitions)
                {
                    IEnumerable<ICondition> conditions = transition?.Data?.Conditions;
                    if (conditions == null)
                    {
                        continue;
                    }

                    foreach (ICondition condition in conditions)
                    {
                        if (condition is FallbackCondition conditionPlaceholder)
                        {
                            AddUnique(keys, conditionPlaceholder.TypeKey);
                        }
                    }
                }
            }

            return keys;
        }

        private static void AddUnique(List<string> keys, string key)
        {
            if (!keys.Contains(key))
            {
                keys.Add(key);
            }
        }

        ///<inheritdoc />
        public override IStageProcess GetActiveProcess()
        {
            return new CompositeProcess(new FoldedActiveProcess<IStepChild>(Data), new ActiveProcess(Data), new UnlockProcess(Data));
        }

        ///<inheritdoc />
        public override IStageProcess GetDeactivatingProcess()
        {
            return new CompositeProcess(new FoldedDeactivatingProcess<IStepChild>(Data), new LockProcess(Data));
        }

        ///<inheritdoc />
        public override IStageProcess GetAbortingProcess()
        {
            return new CompositeProcess(new AbortingProcess(Data), new ParallelAbortingProcess<EntityData>(Data));
        }

        ///<inheritdoc />
        protected override IConfigurator GetConfigurator()
        {
            return new FoldedLifeCycleConfigurator<IStepChild>(Data);
        }

        ///<inheritdoc />
        IStepData IDataOwner<IStepData>.Data
        {
            get { return Data; }
        }

        protected Step() : this(null)
        {
        }

        public Step(string name)
        {
            StepMetadata = new StepMetadata();
            StepMetadata.Guid = Id;

            Data.Transitions = new TransitionCollection();
            Data.Behaviors = new BehaviorCollection();
            Data.Name = name;

            if (LifeCycleLoggingConfig.Instance.LogSteps)
            {
                LifeCycle.StageChanged += (sender, args) => { Debug.LogFormat("{0}<b>Step</b> <i>'{1}'</i> is <b>{2}</b>.\n", ConsoleUtils.GetTabs(), Data.Name, LifeCycle.Stage); };
            }
        }

        [OnDeserialized]
        private void OnDeserialized(StreamingContext context)
        {
            StepMetadata = StepMetadata ?? new StepMetadata();

            if (StepMetadata.Guid == Guid.Empty)
            {
                StepMetadata.Guid = Id;
            }
            else
            {
                SetId(StepMetadata.Guid);
            }
        }
    }
}
