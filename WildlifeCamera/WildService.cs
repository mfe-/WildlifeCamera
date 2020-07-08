using Get.the.solution.Image.Contract;
using Get.the.solution.Image.Manipulation.Service.UWP;
using Image.Operation;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;

namespace WildlifeCamera
{
    public class WildService : IDisposable
    {
        private readonly MediaCaptureService _mediaCaptureService;

        public WildService(MediaCaptureService mediaCaptureService)
        {
            this._mediaCaptureService = mediaCaptureService;
        }

        public async Task<List<double>> SetStandard_deviationAsync(TimeSpan timeSpan, SoftwareBitmap referenceSoftwareBitmap = null, Nullable<TimeSpan> delayBetweenTakingVideoFrames = null, IProgress<double> progress = null)
        {
            List<double> standard_deviationList = new List<double>();
            if (delayBetweenTakingVideoFrames == null)
            {
                delayBetweenTakingVideoFrames = TimeSpan.FromMilliseconds(500);
            }

            if (referenceSoftwareBitmap == null)
            {
                referenceSoftwareBitmap = await _mediaCaptureService.TakePictureAsync((s) => s.EditPixels(ToGrayScaleOperator.ToGrayScale));
                ReferenceSoftwareBitmap = new SoftwareBitmap(referenceSoftwareBitmap.BitmapPixelFormat, referenceSoftwareBitmap.PixelWidth, referenceSoftwareBitmap.PixelHeight, BitmapAlphaMode.Premultiplied);
                referenceSoftwareBitmap.CopyTo(ReferenceSoftwareBitmap);
            }

            var substractOperator = new SubstractOperator();
            List<IEditPixelOperator> editPixelOperatorList = new List<IEditPixelOperator>()
                {
                    new ToGrayScaleOperator(),
                    substractOperator
                };
            DateTime timeToStop = DateTime.Now.Add(timeSpan);
            while (DateTime.Now < timeToStop)
            {
                SoftwareBitmap softwareBitmap = await _mediaCaptureService.TakePictureAsync();
                softwareBitmap.EditPixels(ToGrayScaleOperator.ToGrayScale);
                //perform to grayscale and then substract image from reference
                softwareBitmap.EditPixels(referenceSoftwareBitmap, editPixelOperatorList);
                //get standard deviation
                Tuple<double, double, double> deviation = substractOperator.Result;

                standard_deviationList.Add(deviation.Item1);

                if (progress != null)
                {
                    progress.Report(deviation.Item1);
                }
                await Task.Delay(delayBetweenTakingVideoFrames.Value);
            }
            return standard_deviationList;
        }
        public void StopImageJob()
        {
            _startImageJob = !_startImageJob;
            //todo during stopping /disposing StartimageJob can accessing image objects which are disposed.
            //return a task in StopImageJob which returns the function only when the while loop is finished
        }
        public bool ImageJobRunning
        {
            get
            {
                return _startImageJob;
            }
        }
        private bool _startImageJob = true;
        public async Task StartImageJobAsync(SoftwareBitmap referenceSoftwareBitmap, TimeSpan jobTimeDelayTimeSpan, double standardDeviationThreshold, Nullable<CancellationToken> cancellationToken = null, IProgress<double> progress = null)
        {
            _startImageJob = true;
            var substractOperator = new SubstractOperator();
            List<IEditPixelOperator> editPixelOperatorList = new List<IEditPixelOperator>()
            {
                new ToGrayScaleOperator(),
                substractOperator
            };
            //editpixel action
            do
            {
                //take picture
                SoftwareBitmap currentSoftwareBitmap = await _mediaCaptureService.TakePictureAsync();
                //copy the picture to calculate the standard deviation
                SoftwareBitmap copySoftwareBitmap = SoftwareBitmap.Copy(currentSoftwareBitmap);
                //perform to grayscale and then substract image from reference
                copySoftwareBitmap.EditPixels(referenceSoftwareBitmap, editPixelOperatorList);
                //get standard deviation
                Tuple<double, double, double> deviation = substractOperator.Result;

                progress.Report(deviation.Item1);

                if (deviation.Item1 > standardDeviationThreshold)
                {
                    var storageFile = await FileService.GenerateStorageFile();
#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
                    currentSoftwareBitmap.ToStorageFile(storageFile);
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed

                }

                await Task.Delay(jobTimeDelayTimeSpan);
                if (cancellationToken.HasValue && cancellationToken.Value.IsCancellationRequested)
                {
                    _startImageJob = false;
                }
            }
            while (_startImageJob);

            //cancellationToken.ThrowIfCancellationRequested();
        }

        public void Dispose()
        {
            if (ReferenceSoftwareBitmap != null)
            {
                ReferenceSoftwareBitmap.Dispose();
                ReferenceSoftwareBitmap = null;
            }
        }

        public SoftwareBitmap ReferenceSoftwareBitmap { get; set; }
    }
}
