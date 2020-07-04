using Get.the.solution.UWP.XAML;
using System;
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
        private readonly IUnityContainer _UnityContainer;
        private readonly SettingsService _SettingsService;
        private readonly LoggerService _LoggerService;

        public SettingsService SettingsService
        {
            get
            {
                return _SettingsService;
            }
        }
        public LoggerService LoggerService
        {
            get
            {
                return _LoggerService;
            }
        }

        public SettingsControl()
        {
            this.InitializeComponent();
            _UnityContainer = (Application.Current as App).UnityContainer;
            _SettingsService = _UnityContainer.Resolve<SettingsService>();
            _LoggerService = _UnityContainer.Resolve<LoggerService>();
            DataContextChanged += SettingsControl_DataContextChanged;
        }
        

        private String _AppVersion;
        public String AppVersion
        {
            get { return _AppVersion; }
            set { SetProperty(ref _AppVersion, value, nameof(AppVersion)); }
        }

        private void SettingsControl_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        {
            AppVersion = AppHelper.GetAppVersion();
        }

        private IEnumerable<string> _LogHistory;
        public IEnumerable<string> LogHistory
        {
            get { return _LogHistory; }
            set { SetProperty(ref _LogHistory, value, nameof(LogHistory)); }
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