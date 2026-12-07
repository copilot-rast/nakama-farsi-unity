using System;
using System.Collections.Generic;
using NakamaFarsi.Sdk.Media;

namespace PolicePatrol.Sdk.Content
{
    public static class ContentProvider
    {
        public static MediaClient Client => PolicePatrolSdk.Client?.Core.Media;

        public static void GetContent(string contentId, Action<ApiResult<ContentResult>> onComplete) =>
            GetContent(contentId, null, onComplete);

        public static void GetContent(string contentId, string sizeClass, Action<ApiResult<ContentResult>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.GetContentAsync(contentId, sizeClass), null, MediaClient.ContentRpc);

        public static void GetContentByTitle(string title, Action<ApiResult<ContentResult>> onComplete) =>
            GetContentByTitle(title, null, onComplete);

        public static void GetContentByTitle(string title, string sizeClass, Action<ApiResult<ContentResult>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.GetContentByTitleAsync(title, sizeClass), null, MediaClient.ContentRpc);

        public static void GetCollection(string collectionId, Action<ApiResult<CollectionResult>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.GetCollectionAsync(collectionId), null, MediaClient.CollectionRpc);

        public static void GetCollectionItem(string collectionId, Action<ApiResult<CollectionItemResult>> onComplete) =>
            GetCollectionItem(collectionId, CollectionItemMode.Default, onComplete);

        public static void GetCollectionItem(string collectionId, CollectionItemMode mode, Action<ApiResult<CollectionItemResult>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.GetCollectionItemAsync(collectionId, mode), null, MediaClient.CollectionItemRpc);

        public static void PickFromCollection(string collectionId, CollectionItemMode mode, Action<ApiResult<CollectionItemResult>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.PickFromCollectionAsync(collectionId, mode), null, MediaClient.CollectionRpc);

        public static void GetAllCollections(Action<ApiResult<CollectionsResult>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.GetAllCollectionsAsync(), null, MediaClient.CollectionsRpc);

        public static void ReportView(string collectionId, string contentId, Action<ApiResult<ContentViewReport>> onComplete = null) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.ReportViewAsync(collectionId, contentId), null, MediaClient.ViewRpc);

        public static void ReportViewByTitle(string collectionId, string title, Action<ApiResult<ContentViewReport>> onComplete = null) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.ReportViewByTitleAsync(collectionId, title), null, MediaClient.ViewRpc);

        public static void ReportViews(IEnumerable<ContentViewItem> items, Action<ApiResult<ContentViewReport>> onComplete = null) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.ReportViewsAsync(items), null, MediaClient.ViewRpc);

        public static void ReportClick(string collectionId, string contentId, Action<ApiResult<ContentClickResult>> onComplete = null) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.ReportClickAsync(collectionId, contentId), null, MediaClient.ClickRpc);

        public static void ReportClickByTitle(string collectionId, string title, Action<ApiResult<ContentClickResult>> onComplete = null) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.ReportClickByTitleAsync(collectionId, title), null, MediaClient.ClickRpc);

        public static void EnsureFile(ContentFile file, Action<ApiResult<string>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, c => c.Core.Media.EnsureFileAsync(file), null, "content file");

        public static ContentPruneResult PruneCache(long maxBytes = -1) => Client?.PruneCache(maxBytes) ?? new ContentPruneResult();
    }
}
