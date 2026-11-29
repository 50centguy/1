using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BorderRepair.RepairProps.Tests
{
    public sealed partial class Berth04PlayableTests
    {
        [UnityTest]
        public IEnumerator WaitingRoomEquipmentAndCustomerView()
        {
            var fiddles = Object.FindObjectsByType<B1Fiddle>(FindObjectsSortMode.None);
            var water = fiddles.Single(f => f.kind == B1FiddleKind.WaterDispenser);
            var radio = fiddles.Single(f => f.kind == B1FiddleKind.Radio);
            var unit = water.item.parent;
            var wall = unit.parent.Find("Walls - notices and clock");
            var filter = unit.Find("FilterDispenser").GetComponent<MeshRenderer>();
            Assert.That(filter.sharedMaterial.name, Is.EqualTo("EquipmentFinish"));
            Assert.That(water.Stack.name, Is.EqualTo("Paper cups"));
            Assert.That(water.item.GetComponent<Renderer>().enabled, Is.True);
            Assert.That(water.second.GetComponent<Renderer>().enabled, Is.False);
            Assert.That(water.second.Find("FilterIndicator"), Is.Not.Null);
            Assert.That(water.GetComponent<BoxCollider>().bounds.max.y, Is.EqualTo(filter.bounds.max.y + .02f).Within(.002f));
            Assert.That(wall.Find("ShiftClock"), Is.Not.Null);
            Assert.That(wall.Find("Clock face").GetComponent<Renderer>().enabled, Is.False);
            Assert.That(wall.Find("Notice board").GetComponent<Renderer>().sharedMaterial.name, Is.EqualTo("NightIntakePrint"));
            Assert.That(wall.Find("Care poster").GetComponent<Renderer>().sharedMaterial.name, Is.EqualTo("WinterCarePrint"));
            var terminal = GameObject.Find("PortTerminal");
            Assert.That(terminal, Is.Not.Null);
            Assert.That(terminal.transform.parent.Find("Casing").GetComponent<Renderer>().enabled, Is.False);
            Assert.That(radio.item.Find("PortTuner"), Is.Not.Null);
            Assert.That(radio.glows.Single().enabled, Is.True);
            var sill = radio.item.parent;
            var top = sill.Find("Worktop").GetComponent<Renderer>();
            var cabinet = sill.Find("SillCabinet").GetComponent<Renderer>();
            var plant = sill.Find("SillCactus").GetComponent<Renderer>();
            var oldPot = sill.Find("Tin planter").GetComponent<Renderer>();
            Assert.That(cabinet.bounds.max.y, Is.EqualTo(top.bounds.max.y).Within(.002f));
            Assert.That(cabinet.bounds.size.x, Is.EqualTo(top.bounds.size.x).Within(.002f));
            Assert.That(cabinet.bounds.size.z, Is.EqualTo(top.bounds.size.z).Within(.002f));
            Assert.That(cabinet.renderingLayerMask, Is.EqualTo(top.renderingLayerMask));
            Assert.That(plant.bounds.min.y, Is.EqualTo(oldPot.bounds.min.y).Within(.002f));
            Assert.That(plant.renderingLayerMask, Is.EqualTo(oldPot.renderingLayerMask));
            Assert.That(cabinet.sharedMaterial.name, Is.EqualTo("SillFinish"));
            Assert.That(radio.item.Find("PortTuner").GetComponent<Renderer>().sharedMaterial, Is.SameAs(cabinet.sharedMaterial));
            Assert.That(top.enabled || oldPot.enabled, Is.False);


            var uses = water.Uses;
            water.PressTap(true);
            water.PressTap(false);
            Assert.That(water.Uses, Is.EqualTo(uses + 1));
            for (int i = 1; i <= 3; i++)
            {
                radio.Use();
                Assert.That(radio.State, Is.EqualTo(i % 3));
            }

            var join = Berth04Playable.Current.Join;
            bool shaders = Berth04Measure.SyncShaders();
            try
            {
                // Identical player pose to the original 05-waiting.jpg.
                join.Walker.PlaceAt(new Vector3(1.46f, .05f, -1.62f), 106f, 10f);
                for (int i = 0; i < 6; i++) yield return null;
                Berth04Measure.WarmUp(join.Eye, () => join.Evaluate(join.Eye));
                Berth04Measure.Frame(join.Eye, "waiting-room-equipment.jpg", () => join.Evaluate(join.Eye));
            }
            finally { Berth04Measure.RestoreShaders(shaders); }
        }
    }
}
