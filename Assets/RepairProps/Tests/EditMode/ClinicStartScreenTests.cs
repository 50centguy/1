using BorderRepair.RepairProps;
using NUnit.Framework;
using UnityEngine;

namespace BorderRepair.RepairProps.Tests
{
    public sealed class ClinicStartScreenTests
    {
        [Test]
        public void PublishedStringsAreTheOnesAgreedFor()
        {
            Assert.AreEqual("港口修理店", ClinicStartScreenRuntime.Title);
            Assert.AreEqual("HARBOR REPAIR SHOP", ClinicStartScreenRuntime.Subtitle);
            CollectionAssert.AreEqual(new[] { "开始营业", "退出" }, ClinicStartScreenRuntime.MenuItems);
        }

        [Test]
        public void FactoryBuildsThePageUnderTheGivenCanvasAndDrawsThoseStrings()
        {
            var canvas = new GameObject("StartScreenTestCanvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var screen = ClinicStartScreenRuntime.Create(canvas.transform);

                Assert.IsNotNull(screen);
                Assert.AreSame(canvas.transform, screen.transform.parent);
                Assert.AreEqual(0, screen.SelectedIndex, "The first item, 开始营业, starts selected.");
                var drawn = screen.RenderedTexts;
                CollectionAssert.Contains(drawn, ClinicStartScreenRuntime.Title);
                CollectionAssert.Contains(drawn, ClinicStartScreenRuntime.Subtitle);
                foreach (var item in ClinicStartScreenRuntime.MenuItems) CollectionAssert.Contains(drawn, item);
                Assert.IsFalse(string.Join("\n", drawn).Contains("Esc"), "Esc does nothing on this page, so the page must not offer it.");
            }
            finally
            {
                Object.DestroyImmediate(canvas);
            }
        }
    }
}
