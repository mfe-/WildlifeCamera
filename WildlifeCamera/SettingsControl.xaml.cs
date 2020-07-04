using System.Collections.Generic;
using System.ComponentModel;
using Unity;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace WildlifeCamera
{
    public sealed partial class SettingsControl : UserControl, INotifyPropertyChanged
    {
        private IUnityContainer _UnityContainer;
        private SettingsService _SettingsService;

        public SettingsService SettingsService
        {
            get
            {
                return _SettingsService;
            }
        }

        public SettingsControl()
        {
            this.InitializeComponent();
            _UnityContainer = (Application.Current as App).UnityContainer;
            _SettingsService = _UnityContainer.Resolve<SettingsService>();
            DataContextChanged += SettingsControl_DataContextChanged;
        }

        private void SettingsControl_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        {
            
        }
        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
        private bool SetProperty<T>(ref T field, T value, string propertyName)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }
}