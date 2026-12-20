using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace POE2FilterAudioImage.Frontend.ViewModels {
    internal abstract class ViewModelBase : INotifyPropertyChanged {
        public event PropertyChangedEventHandler PropertyChanged;

        protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string property = null) {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            var changed = PropertyChanged;
            if (changed != null) changed(this, new PropertyChangedEventArgs(property));
            return true;
        }
    }
}
