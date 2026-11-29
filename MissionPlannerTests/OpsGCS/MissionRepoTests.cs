using System;
using System.IO;
using System.Linq;
using MissionPlanner.OpsGCS.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MissionPlannerTests.OpsGCS
{
    [TestClass]
    public class MissionRepoTests
    {
        private string _dir;

        private const string Wp = "QGC WPL 110\r\n0\t1\t0\t16\t0\t0\t0\t0\t40.70000000\t23.20000000\t75.00\t1\r\n1\t0\t3\t16\t0\t0\t0\t0\t40.71000000\t23.21000000\t120.00\t1\r\n";

        [TestInitialize]
        public void Init()
        {
            _dir = Path.Combine(Path.GetTempPath(), "opsgcs-repo-" + Guid.NewGuid().ToString("N"));
        }

        [TestCleanup]
        public void Done()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        [TestMethod]
        public void SavesListsLoadsAndReplaces()
        {
            var repo = new MissionRepo(_dir);
            var id = repo.Save(Wp, new MissionMeta { Name = "Ridge / survey: B", Items = 1, RouteM = 1300 });
            Assert.AreEqual("Ridge _ survey_ B.waypoints", id);
            Assert.AreEqual(Wp, repo.Load(id));

            var id2 = repo.Save(Wp, new MissionMeta { Name = "Ridge / survey: B" });
            Assert.AreNotEqual(id, id2); // same name, new entry
            var again = repo.Save(Wp.Replace("120.00", "150.00"), new MissionMeta { Name = "Ridge / survey: B", Items = 1 }, id);
            Assert.AreEqual(id, again);
            StringAssert.Contains(repo.Load(id), "150.00");

            var list = repo.List();
            Assert.AreEqual(2, list.Count);
            Assert.IsTrue(list.All(e => e.Meta.Source == "saved"));
        }

        [TestMethod]
        public void VehicleCopiesAreNotDuplicated()
        {
            var repo = new MissionRepo(_dir);
            var a = repo.Save(Wp, new MissionMeta { Name = "FW-1 mission", Source = "written", Vehicle = "FW-1" });
            var b = repo.Save(Wp.Replace("\r\n", "\n"), new MissionMeta { Name = "FW-1 mission", Source = "written", Vehicle = "FW-1" });
            Assert.AreEqual(a, b); // identical apart from line endings
            var c = repo.Save(Wp, new MissionMeta { Name = "FW-1 mission", Source = "read", Vehicle = "FW-1" });
            Assert.AreNotEqual(a, c); // read is kept apart from written
            StringAssert.Contains(a, " written ");
        }

        [TestMethod]
        public void ImportedFilesAppearAndRemovedOnesMoveAside()
        {
            var repo = new MissionRepo(_dir);
            Directory.CreateDirectory(_dir);
            File.WriteAllText(Path.Combine(_dir, "from_field_laptop.waypoints"), Wp);
            var e = repo.List().Single();
            Assert.AreEqual("imported", e.Meta.Source);
            Assert.AreEqual("from field laptop", e.Meta.Name);
            Assert.AreEqual(1, e.Meta.Items);

            repo.Remove(e.Id);
            Assert.AreEqual(0, repo.List().Count);
            Assert.AreEqual(1, Directory.GetFiles(Path.Combine(_dir, "_removed")).Length);
        }

        [TestMethod]
        public void RejectsPathsAndNonMissions()
        {
            var repo = new MissionRepo(_dir);
            Assert.ThrowsException<ArgumentException>(() => repo.Load(@"..\secret.waypoints"));
            Assert.ThrowsException<ArgumentException>(() => repo.Load("sub/x.waypoints"));
            Assert.ThrowsException<ArgumentException>(() => repo.Load("notes.txt"));
            Assert.ThrowsException<ArgumentException>(() => repo.Save("hello", new MissionMeta { Name = "x" }));
            Assert.ThrowsException<ArgumentException>(() => repo.Save(Wp, new MissionMeta { Name = "x" }, @"..\x.waypoints"));
            Assert.IsFalse(MissionRepo.IsSafeId("C:\\x.waypoints"));
        }
    }
}
