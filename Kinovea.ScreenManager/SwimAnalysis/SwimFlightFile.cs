#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using Kinovea.Video;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (Swim 2.52.0) The block and the flight of an attempt, read in the recorded file of the camera out of the water at the blocks once
    /// the recording stopped: the skeleton of the swimmer (the pose models of the analysis) from just before the horn, image after image,
    /// and the places of his nose along the image while it is seen, from the block through the air to the entry into the water (the nose
    /// not seen any more once he moved: under the water, behind the splash). Each image timed from the horn as the analysis times it.
    /// In the queue of the files read again (SwimLineFile), below the priority of the recording.
    /// </summary>
    public static class SwimFlightFile
    {
        /// <summary>Seconds read before the horn, and after it at most.</summary>
        public const double Before = 0.2, After = 2.5;

        /// <summary>The nose counts from this visibility in the skeleton.</summary>
        public const float NoseVisible = 0.5f;

        /// <summary>
        /// The reading stops once the swimmer is lost this many images in a row, or his nose for NoseLost seconds after he moved (three
        /// images at least); and when he is not found in the first NotFound images.
        /// </summary>
        public const int LostLimit = 8, NotFound = 30;
        public const double NoseLost = 0.08;

        /// <summary>The swimmer moved: his nose this part of the width of the image from its first place.</summary>
        public const float Moved = 0.15f;

        /// <summary>The width of the images given to the pose models (the swimmer some 300 pixels long in a view of 5 to 6 m).</summary>
        public const int WorkWidth = 960;

        /// <summary>The images read a second at most (a faster camera: one image in two, …).</summary>
        public const double MostPerSecond = 100;

        private static SwimPoseNet net;
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>
        /// The flight read in the background; 'done' gets the track (its places and scale those of 'place'; no samples: no flight found;
        /// null: the file could not be read) on the thread of the reading. 'hornFrame': the frame of the horn in the file (the frames from
        /// its first image); 'fps': the images per second of the capture.
        /// </summary>
        public static void ReadLater(string path, double hornFrame, double fps, SwimLiveTrack place, Action<SwimLiveTrack> done)
        {
            Thread thread = new Thread(() =>
            {
                SwimLiveTrack flight = null;
                try
                {
                    lock (SwimLineFile.Queue)
                        flight = Read(path, hornFrame, fps, place);
                }
                catch (Exception e)
                {
                    log.Error("Error while reading the flight in the recorded file of the camera out of the water.", e);
                    flight = null;
                }

                if (done != null)
                    done(flight);
            });
            thread.IsBackground = true;
            thread.Priority = ThreadPriority.BelowNormal;
            thread.Name = "Swim flight file";
            thread.Start();
        }

        /// <summary>The flight read in a recorded file (see ReadLater); null when the file or the pose models cannot be read.</summary>
        public static SwimLiveTrack Read(string path, double hornFrame, double fps, SwimLiveTrack place)
        {
            if (place == null || string.IsNullOrEmpty(path) || !System.IO.File.Exists(path) || fps <= 0 || double.IsNaN(hornFrame) || hornFrame < 0 || !SwimPoseNet.Available)
                return null;

            VideoReader reader = null;
            try
            {
                reader = VideoTypeManager.GetVideoReader(System.IO.Path.GetExtension(path));
                if (reader == null)
                    return null;

                reader.Options = VideoOptions.Default;
                if (reader.Open(path) != OpenVideoResult.Success)
                    return null;

                VideoInfo info = reader.Info;
                double perFrame = info.AverageTimeStampsPerFrame;
                Size reference = info.ReferenceSize;
                if (perFrame <= 0 || reference.Width < 64 || reference.Height < 64)
                    return null;

                // Smaller than the file (each pixel the mean of its part of it: the raw pictures of a grey camera give a true grey).
                int width = Math.Min(WorkWidth, reference.Width);
                int height = Math.Max(2, (int)Math.Round(width * (double)reference.Height / reference.Width));
                int step = Math.Max(1, (int)Math.Round(fps / MostPerSecond));
                int noseLostImages = Math.Max(3, (int)Math.Round(NoseLost * fps / step));
                long from = info.FirstTimeStamp + (long)Math.Round(Math.Max(0, hornFrame - Before * fps) * perFrame);
                long to = info.FirstTimeStamp + (long)Math.Round((hornFrame + After * fps) * perFrame);

                if (net == null)
                    net = new SwimPoseNet();

                // The swimmer on the block: at the line of the camera (the wall of the start), searched over the height of the image.
                SwimPoseTracker tracker = new SwimPoseTracker(new PointF(place.Line * width, height * 0.5f), Math.Max(320f, height));
                List<SwimLineSample> samples = new List<SwimLineSample>();
                float firstNose = float.NaN;
                bool moved = false;
                int noseLost = 0, images = 0, found = 0;
                reader.BeforeFrameEnumeration();
                try
                {
                    bool more = reader.MoveTo(from, from);
                    while (true)
                    {
                        VideoFrame frame = reader.Current;
                        if (frame == null || frame.Image == null || frame.Timestamp > to)
                            break;

                        double index = (frame.Timestamp - info.FirstTimeStamp) / perFrame;
                        double seconds = (index - hornFrame) / fps;
                        SwimPose pose;
                        using (OpenCvSharp.Mat bgr = SwimStrokeVideo.ToWorking(frame.Image, width, height))
                            pose = tracker.Next(part => net.Detect(bgr, part), (hip, body) => net.Landmarks(bgr, hip, body));

                        images++;
                        if (pose != null)
                            found++;

                        float x = pose == null ? float.NaN : pose.X[SwimJoints.Nose] / width;
                        if (pose != null && pose.Visibility[SwimJoints.Nose] >= NoseVisible && x >= 0 && x <= 1)
                        {
                            if (float.IsNaN(firstNose))
                                firstNose = x;
                            if (Math.Abs(x - firstNose) >= Moved)
                                moved = true;

                            samples.Add(new SwimLineSample(seconds, x));
                            noseLost = 0;
                        }
                        else if (moved)
                        {
                            noseLost++;
                        }

                        if (tracker.Found && tracker.Lost >= LostLimit)
                            break;
                        if (moved && noseLost >= noseLostImages)
                            break;
                        if (!tracker.Found && images >= NotFound)
                            break;
                        if (!more)
                            break;

                        more = reader.MoveNext(step - 1, true);
                    }
                }
                finally
                {
                    reader.AfterFrameEnumeration();
                }

                // The way he goes in the image: from his first place to his last one.
                int way = 0;
                if (samples.Count >= 2)
                {
                    float d = samples[samples.Count - 1].Head - samples[0].Head;
                    if (Math.Abs(d) >= Moved)
                        way = d > 0 ? 1 : -1;
                }

                SwimLiveTrack flight = new SwimLiveTrack
                {
                    Number = place.Number,
                    Camera = place.Camera,
                    Distance = place.Distance,
                    Line = place.Line,
                    Width = place.Width,
                    Poles = place.Poles == null ? new List<SwimPoleMark>() : place.Poles.Where(p => p != null).Select(p => p.Copy()).ToList(),
                    Way = way,
                    Flight = true,
                    Exact = true,
                    Samples = moved && way != 0 ? samples : new List<SwimLineSample>()
                };

                log.DebugFormat("Flight read again in its file: {0} images, the swimmer in {1}, {2} places of the nose{3}.", images, found, flight.Samples.Count,
                    flight.Samples.Count > 0 ? string.Format(System.Globalization.CultureInfo.InvariantCulture, ", the last {0:0.00} s after the horn", flight.Samples[flight.Samples.Count - 1].Seconds) : "");
                return flight;
            }
            finally
            {
                if (reader != null)
                {
                    try
                    {
                        if (reader.Loaded)
                            reader.Close();
                    }
                    catch (Exception e)
                    {
                        log.Error("Could not close the recorded file read for the flight.", e);
                    }
                }
            }
        }
    }
}
