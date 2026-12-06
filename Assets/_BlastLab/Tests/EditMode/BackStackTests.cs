using BlastLab.Application;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class BackStackTests
    {
        private sealed class FakeHandler : IBackHandler
        {
            public bool Open;
            public int Calls;

            public bool TryHandleBack()
            {
                Calls++;
                if (!Open) return false;
                Open = false;
                return true;
            }
        }

        [Test]
        public void Empty_DoesNotConsume() => Assert.IsFalse(new BackStack().TryHandle());

        [Test]
        public void NewestHandlerIsAskedFirst_AndStopsTheChain()
        {
            var stack = new BackStack();
            var older = new FakeHandler { Open = true };
            var newer = new FakeHandler { Open = true };
            stack.Add(older);
            stack.Add(newer);

            Assert.IsTrue(stack.TryHandle());
            Assert.IsFalse(newer.Open);
            Assert.IsTrue(older.Open, "only one handler consumes a press");
            Assert.AreEqual(0, older.Calls);

            Assert.IsTrue(stack.TryHandle());
            Assert.IsFalse(older.Open);
            Assert.IsFalse(stack.TryHandle(), "nothing open any more");
        }

        [Test]
        public void AddTwice_AddsOnce_AndRemoveForgetsIt()
        {
            var stack = new BackStack();
            var handler = new FakeHandler { Open = true };
            stack.Add(handler);
            stack.Add(handler);
            stack.Add(null);
            Assert.AreEqual(1, stack.Count);

            stack.Remove(handler);
            Assert.AreEqual(0, stack.Count);
            Assert.IsFalse(stack.TryHandle());
            Assert.AreEqual(0, handler.Calls);
        }
    }
}
