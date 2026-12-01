using System;
using System.Collections.Generic;
using System.Linq;
using MergeImages.Core;
using MergeImages.UI.Models;
using Microsoft.FSharp.Collections;
using BgFill = MergeImages.Core.Types.BackgroundFill;
using CoreColor = MergeImages.Core.Types.Color;
using CoreImageSource = MergeImages.Core.Types.ImageSource;
using CoreMergeDirection = MergeImages.Core.Types.MergeDirection;
using CoreMergeOptions = MergeImages.Core.Types.MergeOptions;
using CoreMergeRequest = MergeImages.Core.Types.MergeRequest;

namespace MergeImages.UI.Services
{
    public static class CoreMergeInvoker
    {
        public static byte[] MergeVertical(IReadOnlyList<string> orderedImagePaths)
        {
            return Invoke(orderedImagePaths, CoreMergeDirection.Vertical, BgFill.Transparent);
        }

        public static BgFill ConvertBackground(BackgroundColorChoice choice)
        {
            return choice switch
            {
                BackgroundColorChoice.White => BgFill.NewSolid(new CoreColor(255, 255, 255, 255)),
                BackgroundColorChoice.Black => BgFill.NewSolid(new CoreColor(0, 0, 0, 255)),
                _ => BgFill.Transparent
            };
        }

        public static byte[] Invoke(IReadOnlyList<string> orderedImagePaths, CoreMergeDirection direction, BgFill background)
        {
            var mergeOptions = new CoreMergeOptions(direction, background);
            var images = orderedImagePaths.Select((path, index) => new CoreImageSource(Guid.NewGuid(), path, index));
            var imagesList = ListModule.OfSeq(images);
            var request = new CoreMergeRequest(imagesList, mergeOptions);
            return MergeEngine.mergeImagesBytes(request);
        }
    }
}
