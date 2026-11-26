using Newtonsoft.Json;
using System;
using System.Collections;
using System.Linq;
using System.Runtime.Serialization;
using UnityEngine.Scripting;
using VRBuilder.Core.Attributes;
using VRBuilder.Core.Cloning;
using VRBuilder.Core.Serialization.Pef;

namespace VRBuilder.Core.Behaviors
{
    /// <summary>
    /// This behavior sets the next chapter to an arbitrary chapter and immediately aborts the current chapter.
    /// </summary>
    [DataContract(IsReference = true)]
    [ProcessTypeKey("[VRB]Behaviors.GoToChapter")]
    public class GoToChapterBehavior : Behavior<GoToChapterBehavior.EntityData>
    {
        /// <summary>
        /// Behavior data.
        /// </summary>
        [DisplayName("Go to Chapter")]
        [DataContract(IsReference = true)]
        public class EntityData : IBehaviorData
        {
            /// <summary>
            /// Clone-aware reference to the chapter to jump to.
            /// </summary>
            [DataMember]
            [DisplayName("Chapter")]
            [DisplayTooltip("Chapter to jump to. The current chapter is aborted immediately.")]
            [ProcessParameter("Chapter")]
            public EntityReference<IChapter> ChapterReference { get; } = new EntityReference<IChapter>();

            [DataMember]
            [Obsolete("Use ChapterReference instead.")]
            public Guid ChapterGuid
            {
                get => ChapterReference.Id;
                set => ChapterReference.Set(value);
            }

            public Metadata Metadata { get; set; }

            [IgnoreDataMember]
            public string Name => "Go to Chapter";
        }

        [JsonConstructor, Preserve]
        public GoToChapterBehavior() : this(Guid.Empty)
        {
        }

        public GoToChapterBehavior(Guid chapterGuid)
        {
            Data.ChapterReference.Set(chapterGuid);
        }

        private class ActivatingProcess : StageProcess<EntityData>
        {
            public ActivatingProcess(EntityData data) : base(data)
            {
            }

            /// <inheritdoc />
            public override void Start()
            {
                Guid chapterId = Data.ChapterReference.Id;
                if (chapterId == Guid.Empty)
                {
                    return;
                }

                IChapter chapter = ProcessRunner.Current.Data.Chapters.FirstOrDefault(chapter => chapter.Id == chapterId);

                if (chapter != null)
                {
                    ProcessRunner.SetNextChapter(chapter);
                }

                ProcessRunner.Current.Data.Current?.LifeCycle.Abort();
            }

            /// <inheritdoc />
            public override IEnumerator Update()
            {
                yield return null;
            }

            /// <inheritdoc />
            public override void End()
            {
            }

            /// <inheritdoc />
            public override void FastForward()
            {
            }
        }

        /// <inheritdoc />
        public override IStageProcess GetActivatingProcess()
        {
            return new ActivatingProcess(Data);
        }

    }
}
