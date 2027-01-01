using System.IO;
using System.Linq;
using System.Globalization;
using Hp2.Spells;
using NUnit.Framework;

public class EnemyTests
{
    [TestCase("Easy", 8, 9)]
    [TestCase("Easy", 25, 30)]
    [TestCase("Medium", 25, 50)]
    [TestCase("Hard", 25, 75)]
    public void ConfiguredDamage(string difficulty, int raw, int expected)
    {
        var key = "fDamageMultiplier_" + difficulty + "=";
        var setting = File.ReadLines(Path.Combine(TestContext.CurrentContext.TestDirectory,"DefUser.ini"))
            .Single(line => line.StartsWith(key));
        float multiplier = float.Parse(setting.Substring(key.Length),CultureInfo.InvariantCulture);
        Assert.That(EnemyRules.Damage(raw, multiplier, 1f, false), Is.EqualTo(expected));
    }

    [TestCase(0f, 2, false, 2)]
    [TestCase(.1f, 2, false, 1)]
    [TestCase(3f, 20, true, 0)]
    public void MinimumAndImmunity(float multiplier, int raw, bool suppress, int expected) =>
        Assert.That(EnemyRules.Damage(raw,multiplier,1,suppress),Is.EqualTo(expected));

    [TestCase(0,false,23)]
    [TestCase(1,false,17)]
    [TestCase(2,false,11)]
    [TestCase(0,true,11)]
    [TestCase(1,true,8)]
    [TestCase(2,true,5)]
    public void Basilisk(int difficulty,bool blind,int expected) =>
        Assert.That(EnemyRules.SwordDamage(23,blind,difficulty),Is.EqualTo(expected));

    [TestCase(4f,false,true)]
    [TestCase(4.001f,false,false)]
    [TestCase(0f,true,false)]
    public void BiteAtContact(float distanceSquared,bool captured,bool expected) =>
        Assert.That(EnemyRules.BiteInReach(distanceSquared,2f,captured),Is.EqualTo(expected));

    [TestCase(0f,0f,false)]
    [TestCase(1f,1f,false)]
    [TestCase(.99f,1f,true)]
    public void Detection(float distanceSquared,float radius,bool expected) =>
        Assert.That(EnemyRules.WithinSight(distanceSquared,radius),Is.EqualTo(expected));
}
