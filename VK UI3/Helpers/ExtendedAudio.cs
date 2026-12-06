using System;
using VK_UI3.Controllers;
using VK_UI3.VKs.IVK;


namespace VK_UI3.Helpers
{
    public class ExtendedAudio
    {

        public class SelectedChange : EventArgs
        {
            public bool selected;

            public SelectedChange(bool selected)
            {
                this.selected = selected;
            }
        }

        public event EventHandler trackSelectChanged;

        public void trackSelectChangedInvoke(SelectedChange selectedChange)
        {
            if (trackSelectChanged != null)
                trackSelectChanged.Invoke(iVKGetAudio, selectedChange);
        }

        public long OriginalAudioId { get; set; } = 0;
        public long OriginalOwnerId { get; set; } = 0;
        public bool? IsLikedOverride { get; set; } = null;

        public ExtendedAudio(VkNet.Model.Attachments.Audio audio, IVKGetAudio iVKGetAudio)
        {
            this.audio = audio;
            this.iVKGetAudio = iVKGetAudio;
            if (audio != null)
            {
                if (audio.Id != null) this.OriginalAudioId = (long)audio.Id;
                if (audio.OwnerId != null) this.OriginalOwnerId = (long)audio.OwnerId;
            }
        }

        public bool PlayThis
        {
            get
            {
                var trackdata = VK_UI3.Services.MediaPlayerService._TrackDataThisGet().Result;

                if (trackdata == null || trackdata.audio == null || this.audio == null) return false;

                if (this.audio.Id != 0 && trackdata.audio.Id != 0)
                {
                    return this.audio.Id == trackdata.audio.Id && this.audio.OwnerId == trackdata.audio.OwnerId;
                }

                if (!string.IsNullOrEmpty(this.audio.AccessKey) && !string.IsNullOrEmpty(trackdata.audio.AccessKey))
                {
                    return this.audio.AccessKey == trackdata.audio.AccessKey;
                }

                return false;
            }
        }

        public VkNet.Model.Attachments.Audio audio { get; set; }

        private long? _numberInList;
        public long? NumberInList
        {
            get
            {
                if (_numberInList == null)
                {
                    iVKGetAudio.updateNumbers();
                }
                return _numberInList;
            }
            set
            {
                _numberInList = value;
            }
        }

        public IVKGetAudio iVKGetAudio { get; set; }
    }
}
