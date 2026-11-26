using System;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Builds the <see cref="PefDocument"/> and the <see cref="PefFormRecord"/> from the decisions of <see cref="PefJoinState"/>
    /// (spec section 14.1 step 5). Names, types, kinds, descriptions and unlock entries are copied as the reader gave them. Links
    /// (<c>StartChapter</c>, <c>StartStep</c>, <c>To</c>) and parameters are the values the reference step resolved (task 2.4); a link
    /// that was left out stays null. Each join entity also gets its enclosing chapter and behaviour (by final GUID). Iterative: the
    /// tree is walked with an explicit stack.
    /// </summary>
    internal static class PefProcessBuilder
    {
        /// <summary>
        /// Builds the document and its form record. Only called when the process was kept.
        /// </summary>
        internal static void Build(PefJoinState state, out PefDocument document, out PefFormRecord form)
        {
            document = new PefDocument();
            form = new PefFormRecord();
            form.Parts.AddRange(state.Parts);

            var built = new Dictionary<PefJoinEntity, PefEntity>();
            var pending = new Stack<PefJoinEntity>();

            var process = state.KeptProcess;
            document.Process = (PefProcess)Create(process, form, built);
            pending.Push(process);

            foreach (var entity in state.Entities)
            {
                if (state.IsUnplaced(entity))
                {
                    AddUnplaced(document, Create(entity, form, built));
                    pending.Push(entity);
                }
            }

            while (pending.Count > 0)
            {
                var owner = pending.Pop();
                Attach(state, owner, built, form, pending);
            }
        }

        private static void Attach(
            PefJoinState state,
            PefJoinEntity owner,
            Dictionary<PefJoinEntity, PefEntity> built,
            PefFormRecord form,
            Stack<PefJoinEntity> pending)
        {
            var raw = owner.Raw;
            var ownerEntity = built[owner];

            // What the children of this owner enclose: the owner itself when it is a chapter or a behaviour, otherwise what the owner encloses.
            var chapter = owner.Kind == PefEntityKind.Chapter ? owner.FinalGuid : owner.EnclosingChapterGuid;
            var behavior = owner.Kind == PefEntityKind.Behavior ? owner.FinalGuid : owner.EnclosingBehaviorGuid;

            switch (ownerEntity)
            {
                case PefProcess process:
                    foreach (var child in raw.Chapters)
                    {
                        Add(process.Chapters, Resolve<PefChapter>(state, child, built, form, pending, chapter, behavior));
                    }

                    break;
                case PefChapter chapterEntity:
                    foreach (var child in raw.Steps)
                    {
                        Add(chapterEntity.Steps, Resolve<PefStep>(state, child, built, form, pending, chapter, behavior));
                    }

                    break;
                case PefStep step:
                    foreach (var child in raw.Behaviors)
                    {
                        Add(step.Behaviors, Resolve<PefBehavior>(state, child, built, form, pending, chapter, behavior));
                    }

                    foreach (var child in raw.Transitions)
                    {
                        Add(step.Transitions, Resolve<PefTransition>(state, child, built, form, pending, chapter, behavior));
                    }

                    break;
                case PefTransition transition:
                    foreach (var child in raw.Conditions)
                    {
                        Add(transition.Conditions, Resolve<PefCondition>(state, child, built, form, pending, chapter, behavior));
                    }

                    break;
                case PefBehavior behaviorEntity:
                    foreach (var child in raw.Behaviors)
                    {
                        Add(behaviorEntity.Behaviors, Resolve<PefBehavior>(state, child, built, form, pending, chapter, behavior));
                    }

                    foreach (var child in raw.Chapters)
                    {
                        Add(behaviorEntity.Chapters, Resolve<PefChapter>(state, child, built, form, pending, chapter, behavior));
                    }

                    break;
            }
        }

        /// <summary>
        /// The entity at a child position: an in-place entity, or the definition an include places there. Null for an include that
        /// was removed.
        /// </summary>
        private static T Resolve<T>(
            PefJoinState state,
            PefRawChild child,
            Dictionary<PefJoinEntity, PefEntity> built,
            PefFormRecord form,
            Stack<PefJoinEntity> pending,
            Guid? enclosingChapter,
            Guid? enclosingBehavior) where T : PefEntity
        {
            PefJoinEntity entity;
            if (child.Entity != null)
            {
                entity = state.EntityOf(child.Entity);
            }
            else if (state.TryGetPlacement(child, out var site))
            {
                entity = site.Target;
            }
            else
            {
                return null;
            }

            if (built.TryGetValue(entity, out var existing))
            {
                return (T)existing;
            }

            entity.EnclosingChapterGuid = enclosingChapter;
            entity.EnclosingBehaviorGuid = enclosingBehavior;
            var created = Create(entity, form, built);
            pending.Push(entity);
            return (T)created;
        }

        private static void Add<T>(List<T> list, T item) where T : class
        {
            if (item != null)
            {
                list.Add(item);
            }
        }

        private static PefEntity Create(PefJoinEntity entity, PefFormRecord form, Dictionary<PefJoinEntity, PefEntity> built)
        {
            var guid = entity.FinalGuid;
            var raw = entity.Raw;
            PefEntity created;
            switch (entity.Kind)
            {
                case PefEntityKind.Process:
                    created = new PefProcess(guid) { Name = raw.Name, LocalizationTable = raw.LocalizationTable, StartChapter = entity.ResolvedLink };
                    break;
                case PefEntityKind.Chapter:
                    created = new PefChapter(guid) { Name = raw.Name, StartStep = entity.ResolvedLink };
                    break;
                case PefEntityKind.Step:
                    var step = new PefStep(guid) { Name = raw.Name, Kind = raw.StepKind, Description = raw.Description };
                    foreach (var unlock in raw.Unlock)
                    {
                        var copy = new PefUnlockEntry();
                        copy.Objects.AddRange(unlock.Objects);
                        copy.Properties.AddRange(unlock.Properties);
                        step.Unlock.Add(copy);
                    }

                    created = step;
                    break;
                case PefEntityKind.Transition:
                    created = new PefTransition(guid) { To = entity.ResolvedLink };
                    break;
                case PefEntityKind.Behavior:
                    created = new PefBehavior(guid) { Type = raw.Type, Name = raw.Name, Params = ParamsOf(entity) };
                    break;
                case PefEntityKind.Condition:
                    created = new PefCondition(guid) { Type = raw.Type, Name = raw.Name, Params = ParamsOf(entity) };
                    break;
                default:
                    throw new InvalidOperationException("The entity kind " + entity.Kind + " is not known to the builder.");
            }

            var file = entity.Form == PefForm.Definition ? raw.Location : null;
            form.Set(guid, entity.Slug, entity.Form, file);
            built[entity] = created;
            return created;
        }

        /// <summary>
        /// The parameters of a behaviour or condition in the model. The reference step sets them for every entity in the model, so a
        /// missing value is an internal error and not a file error.
        /// </summary>
        private static PefNode ParamsOf(PefJoinEntity entity)
        {
            if (entity.ResolvedParams == null)
            {
                throw new InvalidOperationException("The parameters of a " + entity.Kind + " in the model were not resolved (internal error).");
            }

            return entity.ResolvedParams;
        }

        private static void AddUnplaced(PefDocument document, PefEntity entity)
        {
            switch (entity)
            {
                case PefChapter chapter:
                    document.UnplacedChapters.Add(chapter);
                    break;
                case PefStep step:
                    document.UnplacedSteps.Add(step);
                    break;
                case PefTransition transition:
                    document.UnplacedTransitions.Add(transition);
                    break;
                case PefBehavior behavior:
                    document.UnplacedBehaviors.Add(behavior);
                    break;
                case PefCondition condition:
                    document.UnplacedConditions.Add(condition);
                    break;
            }
        }
    }
}
