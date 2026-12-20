using System;
using System.Windows.Controls;
using System.Windows.Markup;
using POE2FilterAudioImage.Frontend.ViewModels;

namespace POE2FilterAudioImage.Frontend.Views {
    internal static class ViewLoader {
        // Only load XAML embedded by the build. Profiles cannot supply markup.
        internal static UserControl Create(ViewModelBase model) {
            if (model == null) throw new ArgumentNullException("model");
            string name = model.GetType().Name;
            if (!name.EndsWith("ViewModel", StringComparison.Ordinal))
                throw new ArgumentException("Expected a ViewModel suffix.", "model");
            string resource = typeof(ViewLoader).Namespace + "." +
                name.Substring(0, name.Length - "Model".Length) + ".xaml";
            using (var stream = typeof(ViewLoader).Assembly.GetManifestResourceStream(resource)) {
                if (stream == null) throw new InvalidOperationException("Missing view: " + resource);
                var view = (UserControl)XamlReader.Load(stream);
                view.DataContext = model;
                return view;
            }
        }
    }
}
