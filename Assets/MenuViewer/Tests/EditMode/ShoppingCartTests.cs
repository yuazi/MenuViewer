using MenuViewer.Food;
using NUnit.Framework;

namespace MenuViewer.Tests.EditMode
{
    public sealed class ShoppingCartTests
    {
        [Test]
        public void TryAdd_AcceptsUpToMaxItemsInOrder()
        {
            var cart = new ShoppingCart();

            Assert.IsTrue(cart.TryAdd("caesar_salad"));
            Assert.IsTrue(cart.TryAdd("margherita_pizza"));
            Assert.IsTrue(cart.TryAdd("tomato_soup"));

            Assert.IsTrue(cart.IsFull);
            Assert.AreEqual(3, cart.Count);
            Assert.AreEqual(new[] { "caesar_salad", "margherita_pizza", "tomato_soup" }, cart.ItemIds);
        }

        [Test]
        public void TryAdd_RejectsFourthItem()
        {
            var cart = new ShoppingCart();
            cart.TryAdd("a");
            cart.TryAdd("b");
            cart.TryAdd("c");

            Assert.IsFalse(cart.TryAdd("d"));
            Assert.AreEqual(3, cart.Count);
            Assert.IsFalse(cart.Contains("d"));
        }

        [Test]
        public void TryAdd_RejectsDuplicateAndNullOrEmpty()
        {
            var cart = new ShoppingCart();

            Assert.IsTrue(cart.TryAdd("caesar_salad"));
            Assert.IsFalse(cart.TryAdd("caesar_salad"));
            Assert.IsFalse(cart.TryAdd(null));
            Assert.IsFalse(cart.TryAdd(string.Empty));
            Assert.AreEqual(1, cart.Count);
        }

        [Test]
        public void Remove_RemovesOnlyThatItemAndFreesASlot()
        {
            var cart = new ShoppingCart();
            cart.TryAdd("a");
            cart.TryAdd("b");
            cart.TryAdd("c");

            Assert.IsTrue(cart.Remove("b"));
            Assert.IsFalse(cart.Remove("b"));
            Assert.AreEqual(new[] { "a", "c" }, cart.ItemIds);
            Assert.IsTrue(cart.TryAdd("d"), "Removing an item should free a slot.");
        }

        [Test]
        public void Clear_EmptiesTheCart()
        {
            var cart = new ShoppingCart();
            cart.TryAdd("a");
            cart.TryAdd("b");

            cart.Clear();

            Assert.AreEqual(0, cart.Count);
            Assert.IsFalse(cart.IsFull);
        }

        [Test]
        public void Changed_FiresOnMutationsOnly()
        {
            var cart = new ShoppingCart();
            var changes = 0;
            cart.Changed += () => changes++;

            cart.TryAdd("a");          // +1
            cart.TryAdd("a");          // rejected, no event
            cart.TryAdd(null);         // rejected, no event
            cart.Remove("missing");    // rejected, no event
            cart.Remove("a");          // +1
            cart.Clear();              // already empty, no event
            cart.TryAdd("b");          // +1
            cart.Clear();              // +1

            Assert.AreEqual(4, changes);
        }
    }
}
