using System;
using System.Collections.Generic;
using System.ComponentModel;
using Windows.Storage;

namespace WildlifeCamera
{
    public class SettingsService : INotifyPropertyChanged
    {
        public SettingsService()
        {

        }
        public IDictionary<string, object> Values
        {
            get
            {
                return ApplicationData.Current.LocalSettings.Values;
            }
        }


        private String _DefaultBackgroundColor;
        public String DefaultBackgroundColor
        {
            get
            {
                //from #AARRGGBB string
                string defaultBackgroundColor = (string)Values[nameof(DefaultBackgroundColor)] ?? "#00000000";
                _DefaultBackgroundColor = defaultBackgroundColor;
                return _DefaultBackgroundColor;
            }
            set
            {
                value = value.Replace("\t", String.Empty);
                Values[nameof(DefaultBackgroundColor)] = value;
                SetProperty(ref _DefaultBackgroundColor, value, nameof(DefaultBackgroundColor));
            }
        }


        private String _JobTimeDelayTimeSpan;
        public String JobTimeDelayTimeSpan
        {
            get
            {
                string time = (string)Values[nameof(JobTimeDelayTimeSpan)] ?? TimeSpan.FromMilliseconds(500).ToString();
                _JobTimeDelayTimeSpan = time;
                return _JobTimeDelayTimeSpan;
            }
            set
            {
                TimeSpan timeSpan;
                TimeSpan.TryParse(value, out timeSpan);
                Values[nameof(JobTimeDelayTimeSpan)] = timeSpan.ToString();
                SetProperty(ref _JobTimeDelayTimeSpan, value, nameof(JobTimeDelayTimeSpan));
            }
        }


        private String _RemoteServerIp;
        public String RemoteServerIp
        {
            get
            {
                string remoteip = (string)Values[nameof(RemoteServerIp)] ?? "";
                _RemoteServerIp = remoteip;
                return _RemoteServerIp;
            }
            set
            {
                Values[nameof(RemoteServerIp)] = value;
                SetProperty(ref _RemoteServerIp, value, nameof(RemoteServerIp));
            }
        }

        private String _LocalServerPortnumber;
        public String LocalServerPortnumber
        {
            get
            {
                string portnumber = (string)Values[nameof(LocalServerPortnumber)] ?? "1337";
                _LocalServerPortnumber = portnumber;
                return _LocalServerPortnumber;
            }
            set
            {
                Values[nameof(LocalServerPortnumber)] = value;
                SetProperty(ref _LocalServerPortnumber, value, nameof(LocalServerPortnumber));
            }
        }


        private String _RemoteServerPortnumber;
        public String RemoteServerPortnumber
        {
            get
            {
                string portnumber = (string)Values[nameof(LocalServerPortnumber)] ?? "1337";
                _RemoteServerPortnumber = portnumber;
                return _RemoteServerPortnumber;
            }
            set
            {
                Values[nameof(RemoteServerPortnumber)] = value;
                SetProperty(ref _RemoteServerPortnumber, value, nameof(RemoteServerPortnumber));
            }
        }


        private String _StandardDeviationThreshold;
        public String StandardDeviationThreshold
        {
            get
            {
                _StandardDeviationThreshold = (string)Values[nameof(StandardDeviationThreshold)] ?? "0";
                return _StandardDeviationThreshold;
            }
            set
            {
                double d;
                double.TryParse(value, out d);
                Values[nameof(StandardDeviationThreshold)] = d.ToString();
                SetProperty(ref _StandardDeviationThreshold, d.ToString(), nameof(StandardDeviationThreshold));
            }
        }

        private String _CameraSourceDeviceId;
        public String CameraSourceDeviceId
        {
            get
            {
                _CameraSourceDeviceId = (string)Values[nameof(CameraSourceDeviceId)] ?? "";
                return _CameraSourceDeviceId;
            }
            set
            {
                Values[nameof(CameraSourceDeviceId)] = value;
                SetProperty(ref _CameraSourceDeviceId, value, nameof(CameraSourceDeviceId));
            }
        }



        public event PropertyChangedEventHandler PropertyChanged;
        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
        protected bool SetProperty<T>(ref T field, T value, string propertyName)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }
}
