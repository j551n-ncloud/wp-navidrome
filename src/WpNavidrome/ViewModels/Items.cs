using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media.Imaging;
using AudioPlaybackAgent;

namespace WpNavidrome
{
    public class Bindable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected void Notify(params string[] names)
        {
            var handler = PropertyChanged;
            if (handler == null) return;
            foreach (var name in names) handler(this, new PropertyChangedEventArgs(name));
        }
    }

    // A playlist, album, artist or offline group in a list.
    public class CollectionItem : Bindable
    {
        string sub;
        string status = "";
        BitmapImage cover;

        public CollectionItem(Collection data, string sub)
        {
            Data = data;
            this.sub = sub;
        }

        public Collection Data { get; private set; }
        public string Name { get { return Data.Name; } }

        public string Sub
        {
            get { return sub; }
            set { sub = value; Notify("Sub"); }
        }

        public string Status
        {
            get { return status; }
            set
            {
                if (status == value) return;
                status = value ?? "";
                Notify("Status", "StatusVisibility");
            }
        }

        public Visibility StatusVisibility
        {
            get { return status.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }
        }

        public BitmapImage Cover
        {
            get { return cover; }
            private set { cover = value; Notify("Cover"); }
        }

        public async void LoadCover(int size)
        {
            try
            {
                Cover = await CoverCache.LoadAsync(Data.CoverId, size);
            }
            catch (Exception)
            {
                // No cover is fine.
            }
        }
    }

    // A song in a list, with its download state.
    public class TrackItem : Bindable
    {
        public TrackItem(Track track, string number, string sub)
        {
            Track = track;
            No = number;
            Sub = sub ?? "";
            Refresh();
        }

        public Track Track { get; private set; }
        public string No { get; private set; }
        public string Title { get { return Track.Title; } }
        public string Sub { get; private set; }
        public Visibility SubVisibility { get { return Sub.Length > 0 ? Visibility.Visible : Visibility.Collapsed; } }
        public string Length { get { return Ui.Duration(Track.Duration); } }

        public string StateText { get; private set; }
        public Visibility DoneVisibility { get; private set; }
        public Visibility TextVisibility { get; private set; }
        public Visibility ButtonVisibility { get; private set; }

        // The delete button stands for "on the phone" (it replaces the check).
        public Visibility DeleteVisibility { get; private set; }

        public void Refresh()
        {
            var downloads = DownloadManager.Instance;
            bool done = false, button = false;
            string text = "";

            if (Library.Instance.Has(Track.Id)) done = true;
            else if (downloads.CurrentId == Track.Id) text = downloads.CurrentPercent + " %";
            else if (downloads.IsQueued(Track.Id)) text = "queued";
            else if (!Subsonic.IsPlayable(Track.Suffix) && !AppSettings.ConvertToMp3) text = Track.Suffix;
            else if (!AppSettings.OfflineMode) button = true;

            StateText = text;
            DoneVisibility = done ? Visibility.Visible : Visibility.Collapsed;
            DeleteVisibility = DoneVisibility;
            TextVisibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            ButtonVisibility = button ? Visibility.Visible : Visibility.Collapsed;
            Notify("StateText", "DoneVisibility", "DeleteVisibility", "TextVisibility", "ButtonVisibility");
        }
    }
}
