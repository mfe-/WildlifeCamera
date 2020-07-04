using Get.the.solution.Image.Manipulation.ServiceBase;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;

namespace WildlifeCamera
{
    public class LoggerService : LoggerBaseService
    {
        private readonly ObservableCollection<string> _LogHistory = new ObservableCollection<string>();
        private readonly SynchronizationContext originalContext = SynchronizationContext.Current;
        public ObservableCollection<string> LogHistory
        {
            get
            {
                return _LogHistory;
            }
        }
        private readonly SemaphoreSlim semaphoreSlim = new SemaphoreSlim(1, 1);
        public override void LogEvent(string eventName)
        {
            semaphoreSlim.Wait();
            eventName = $"{DateTime.Now.Hour}:{DateTime.Now.Minute}.{DateTime.Now.Second}{eventName}";
            System.Diagnostics.Debug.WriteLine(eventName);
            if (originalContext != SynchronizationContext.Current)
            {
                originalContext.Post(new SendOrPostCallback((state) => LogHistory.Add((string)state)), eventName);
            }
            else
            {
                _LogHistory.Add(eventName);
            }
            semaphoreSlim.Release();
        }

        public override void LogEvent(string eventName, IDictionary<string, string> data)
        {
            LogEvent(eventName);
            if (data != null)
            {
                foreach (var item in data)
                {
                    LogEvent($"{item.Key}:{item.Value}");
                }
            }
        }
    }
}
