using System;
using System.Collections.Generic;
using NakamaFarsi.Sdk.Media;

namespace PolicePatrol.Sdk.Media
{
    public static class MediaProvider
    {
        public static MediaClient Client => PolicePatrolSdk.Client?.Core.Media;

        public static void GetByPositionId(string positionId, Action<ApiResult<MediaPositionResult>> onComplete) =>
            GetByPositionId(positionId, true, onComplete);

        public static void GetByPositionId(string positionId, bool advance, Action<ApiResult<MediaPositionResult>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.GetByPositionIdAsync(positionId, advance), null, MediaClient.PositionRpc);

        public static void GetAllPositions(Action<ApiResult<MediaPositionsResult>> onComplete) =>
            GetAllPositions(true, false, onComplete);

        public static void GetAllPositions(bool advance, bool downloadSelected, Action<ApiResult<MediaPositionsResult>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.GetAllPositionsAsync(advance, downloadSelected), null, MediaClient.PositionsRpc);

        public static void GetContentByName(string name, Action<ApiResult<MediaContentResult>> onComplete) =>
            GetContentByName(name, null, onComplete);

        public static void GetContentByName(string name, string sizeClass, Action<ApiResult<MediaContentResult>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.GetContentByNameAsync(name, sizeClass), null, MediaClient.ContentRpc);

        public static void ReportView(string positionId, string contentName, Action<ApiResult<MediaViewReport>> onComplete = null) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.ReportViewAsync(positionId, contentName), null, MediaClient.ViewRpc);

        public static void ReportViews(IEnumerable<MediaViewItem> items, Action<ApiResult<MediaViewReport>> onComplete = null) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.ReportViewsAsync(items), null, MediaClient.ViewRpc);

        public static void ReportClick(string positionId, string contentName, Action<ApiResult<MediaClickResult>> onComplete = null) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.ReportClickAsync(positionId, contentName), null, MediaClient.ClickRpc);

        public static void EnsureFile(MediaFile file, Action<ApiResult<string>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.EnsureFileAsync(file), null, "media file");

        public static MediaPruneResult PruneCache(long maxBytes = -1) => Client?.PruneCache(maxBytes) ?? new MediaPruneResult();
    }
}
