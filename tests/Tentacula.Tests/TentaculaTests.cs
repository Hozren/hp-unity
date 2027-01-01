using Hp2.Spells;
using NUnit.Framework;

public class TentaculaTests
{
    [TestCase(-1, "0", "0")]
    [TestCase(0, "", "")]
    [TestCase(1, "0", "0")]
    [TestCase(2, "0,4", "0,180")]
    [TestCase(3, "0,3,5", "0,225,135")]
    [TestCase(4, "0,2,4,6", "0,270,180,90")]
    [TestCase(5, "0,2,4,6", "0,270,180,90")]
    public void AttachmentAndAttackSectors(int count, string sockets, string directions)
    {
        var slots = TentaculaRules.Sockets(count);
        Assert.That(string.Join(",", slots), Is.EqualTo(sockets));
        Assert.That(string.Join(",", System.Array.ConvertAll(slots,
            slot => (360 + (int)TentaculaRules.Yaw(slot)) % 360)), Is.EqualTo(directions));
    }
}
