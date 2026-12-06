using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using MusicX.Core.Models;
using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using TagLib.Asf;
using VK_UI3.Controllers;
using VK_UI3.Helpers;
using VK_UI3.Views;
using VK_UI3.VKs.IVK;
using Windows.Foundation;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace VK_UI3.Controls.Blocks
{
    public partial class ListTracks : UserControl, IBlockAdder, INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }


        public ListTracks()
        {
            InitializeComponent();
            this.DataContextChanged += ListTracks_DataContextChanged;

            this.Loaded += ListTracks_Loaded;
            this.Unloaded += ListTracks_Unloaded;
        }

        private void ListTracks_Unloaded(object sender, RoutedEventArgs e)
        {
            Services.MediaPlayerService.onClickonTrack -= AudioPlayer_onClickonTrack;
            if (connected && sectionAudio != null)
            {
                sectionAudio.onListUpdate -= SectionAudio_onListUpdate;
                connected = false;
            }
            if (myControl != null)
                myControl.loadMore = null;
        }

        private void ListTracks_Loaded(object sender, RoutedEventArgs e)
        {
            Services.MediaPlayerService.onClickonTrack -= AudioPlayer_onClickonTrack;
            Services.MediaPlayerService.onClickonTrack += AudioPlayer_onClickonTrack;

            if (sectionAudio == null && DataContext is Block block)
            {
                BindBlock(block);
            }

            try
            {
                sectionAudio?.NotifyOnListUpdate();
            }
            catch { }

            if (sectionAudio != null && myControl != null)
            {
                if (myControl.ItemsSource == null)
                    myControl.ItemsSource = sectionAudio.listAudio;
                myControl.itsAll = sectionAudio.itsAll;
                myControl.loadMore = sectionAudio.GetTracks;
                if (myControl.CheckIfAllContentIsVisible()) sectionAudio.GetTracks();
            }
        }

        private T FindParentByName<T>(DependencyObject child, string name) where T : FrameworkElement
        {
            DependencyObject parentObject = VisualTreeHelper.GetParent(child);

            while (parentObject != null)
            {
                T parent = parentObject as T;
                if (parent != null && parent.Name == name)
                {
                    return parent;
                }
                parentObject = VisualTreeHelper.GetParent(parentObject);
            }

            return null;
        }



        private void AudioPlayer_onClickonTrack(object sender, EventArgs e)
        {
            if (sectionAudio == null || myControl == null) return;
            SectionView sectionPage = (FindParentByName<Page>(this, "SectionPage") as SectionView);
            if (sectionPage == null) return;

            var audio = sender as ExtendedAudio;
            if (audio?.audio == null) return;

            var ins = sectionAudio.listAudio.IndexOf(audio);

            if (ins < 0)
            {
                audio = sectionAudio.listAudio.FirstOrDefault(a => a?.audio != null && a.audio.Id == audio.audio.Id && a.audio.OwnerId == audio.audio.OwnerId);
                if (audio == null) return;
                ins = sectionAudio.listAudio.IndexOf(audio);
            }

            if (ins >= 0 && ins < myControl.gridView.Items.Count)
            {
                var container = myControl.gridView.ContainerFromIndex(ins) as GridViewItem;
                if (container != null)
                {
                    var transform = container.TransformToVisual(myControl);
                    var position = transform.TransformPoint(new Point(0, 0));
                    double itemHeight = position.Y;
                    double itemWidth = position.X;

                    // Scroll vertically and horizontally
                    sectionPage.ScrollToElement(DataContext as Block, itemHeight);
                    myControl.scrollVi.ChangeView(myControl.scrollVi.HorizontalOffset + itemWidth -20, null, null);
                }
            }
        }


        bool connected = false;
        private Block? _boundBlock;
        private void BindBlock(Block? block)
        {
            try
            {
                if (block == null || ReferenceEquals(_boundBlock, block))
                    return;

                if (connected && sectionAudio != null)
                {
                    sectionAudio.onListUpdate -= SectionAudio_onListUpdate;
                    connected = false;
                }

                _boundBlock = block;
                sectionAudio = new SectionAudio(block, this.DispatcherQueue);
                sectionAudio.countTracks = block.Audios?.Count ?? 0;
                if (!connected)
                {
                    sectionAudio.onListUpdate += SectionAudio_onListUpdate;
                    connected = true;
                }
                if (myControl != null)
                {
                    myControl.ItemsSource = sectionAudio.listAudio;
                    myControl.itsAll = sectionAudio.itsAll;
                    myControl.loadMore = sectionAudio.GetTracks;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ListTracks BindBlock error: {ex.Message}");
            }
        }

        private void ListTracks_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        {
            BindBlock(DataContext as Block);
        }

        private void SectionAudio_onListUpdate(object sender, EventArgs e)
        {
            if (sectionAudio != null && myControl != null && myControl.CheckIfAllContentIsVisible())
            {
                sectionAudio.GetTracks();
            }
        }

        public void AddBlock(Block block)
        {
            if (block == null || sectionAudio == null) return;
            if (block.Audios != null)
            {
                foreach (var item in block.Audios)
                {
                    sectionAudio.listAudio.Add(new ExtendedAudio(item, sectionAudio));
                }
            }
            sectionAudio.countTracks = sectionAudio.listAudio.Count;
            sectionAudio.Next = block.NextFrom;
        }

        private SectionAudio? _sectionAudio;
        public SectionAudio? sectionAudio
        {
            get => _sectionAudio;
            private set
            {
                _sectionAudio = value;
                OnPropertyChanged();
            }
        }
    }
}
 
