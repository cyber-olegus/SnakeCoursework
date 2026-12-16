using System.Numerics;
using System.Text.Json.Nodes;
using NUnit.Framework;
using SnakeCoursework.Core;
using SnakeCoursework.Core.Arcade;
using SnakeCoursework.Core.Persistence;

namespace SnakeCoursework.Tests;

[TestFixture]
public sealed class ArcadeCooperationTests
{
    private static readonly ArcadeOptions Coop = new(Mode: ArcadeMode.LocalCooperative, Columns: 24, Rows: 16,
        InitialWalls: 0, WallLimit: 0, WallEverySeconds: 0, RoundSeconds: ArcadeOptions.UnlimitedSeconds);

    [Test]
    public void BothPeopleControlTheirOwnSnakeOnTheSharedBoard()
    {
        var match = new ArcadeMatch(Coop, 432);
        Assert.That(match.Snapshot.Options.CooperativeTargetPoints, Is.EqualTo(new BigInteger(ArcadeOptions.DefaultCooperativeTargetPoints)));
        var start = match.Snapshot.Fields.Single().Snakes.ToArray();
        match.Start();
        Assert.That(match.TryTurn(1, Direction.Up), Is.True);
        Assert.That(match.TryTurn(2, Direction.Down), Is.True);
        match.Advance(185);

        var snakes = match.Snapshot.Fields.Single().Snakes;
        Assert.That(snakes.All(snake => snake.Active && !snake.IsBot), Is.True);
        Assert.That(snakes[0].Body[0], Is.EqualTo(start[0].Body[0] with { Row = start[0].Body[0].Row - 1 }));
        Assert.That(snakes[1].Body[0], Is.EqualTo(start[1].Body[0] with { Row = start[1].Body[0].Row + 1 }));
    }

    [Test]
    public void OldCooperationRulesStillCountEveryFruitOnce()
    {
        ArenaSnake[] team = [TestSnake(1), TestSnake(2)];
        Eat(team[0], 5, golden: true);
        Eat(team[1], 6, golden: false);

        Assert.That(team.Sum(snake => snake.Score), Is.GreaterThan(ArcadeOptions.CooperativeFruitGoal));
        Assert.That(team.Sum(snake => snake.FruitsEaten), Is.EqualTo(11));
        Assert.That(ArcadeCooperation.Evaluate(team), Is.Null);

        Eat(team[1], 1, golden: false);
        Assert.That(ArcadeCooperation.Evaluate(team), Is.EqualTo(ArcadeFinish.CooperativeGoal));
        team[0].Crash = ArcadeCrash.Body;
        Assert.That(ArcadeCooperation.Evaluate(team), Is.EqualTo(ArcadeFinish.CooperativeCrash));
    }

    [Test]
    public void BothScoresCountAndGoldCanTakeTheTeamPastTheTarget()
    {
        ArenaSnake[] team = [TestSnake(1), TestSnake(2)];
        Eat(team[0], 2, golden: false);
        Assert.That(ArcadeCooperation.Evaluate(team, 4), Is.Null);

        Eat(team[1], 1, golden: true);
        Assert.That(ArcadeCooperation.Evaluate(team, 4), Is.EqualTo(ArcadeFinish.CooperativeGoal));
        Assert.That(ArcadeCooperation.Evaluate(team, 4, fieldFilled: true), Is.EqualTo(ArcadeFinish.CooperativeGoal));
        Assert.That(ArcadeCooperation.Evaluate(team, 6, fieldFilled: true), Is.EqualTo(ArcadeFinish.FieldFilled));

        team[0].Crash = ArcadeCrash.Body;
        Assert.That(ArcadeCooperation.Evaluate(team, 4), Is.EqualTo(ArcadeFinish.CooperativeCrash));
    }

    [Test]
    public void AOnePointTargetEndsTheLiveRoundOnTheFirstFruitAndReplays()
    {
        var options = Coop with { Columns = 12, Rows = 12, CooperativeTargetPoints = BigInteger.One };
        var match = FindFruitBesideFirstPlayer(options);
        match.Start();
        match.Advance(options.InitialStepMilliseconds);

        Assert.That(match.Snapshot.CooperativePoints, Is.EqualTo(1));
        Assert.That(match.Snapshot.Finish, Is.EqualTo(ArcadeFinish.CooperativeGoal));
        Assert.That(match.Snapshot.WinnerId, Is.Null);
        var replay = new ArcadeReplayPlayer(match.CreateReplay(DateTimeOffset.UnixEpoch)!);
        replay.Advance(10_000);

        Assert.That(replay.Snapshot.Finish, Is.EqualTo(ArcadeFinish.CooperativeGoal));
        Assert.That(replay.PositionMilliseconds, Is.EqualTo(options.InitialStepMilliseconds));
    }

    [Test]
    public void TeamTargetAcceptsLargePositiveIntegersAndRejectsOtherInput()
    {
        Assert.That(ArcadeOptions.TryParseCooperativeTarget("  00042  ", out var points), Is.True);
        Assert.That(points, Is.EqualTo(new BigInteger(42)));
        Assert.That(ArcadeOptions.TryParseCooperativeTarget(new string('9', 90), out points), Is.True);
        Assert.That(points, Is.GreaterThan(new BigInteger(long.MaxValue)));
        foreach (string input in new[] { "", "0", "-3", "1.5", "1,5", "пять" })
            Assert.That(ArcadeOptions.TryParseCooperativeTarget(input, out _), Is.False, $"Ввод: {input}");
        Assert.That(() => new ArcadeMatch(Coop with { CooperativeTargetPoints = BigInteger.Zero }, 41),
            Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void TheFirstCollisionEndsTheRoundForTheWholeTeam()
    {
        var match = new ArcadeMatch(Coop, 179);
        match.Start();
        Assert.That(match.TryTurn(1, Direction.Down), Is.True);
        match.Advance(20_000);

        Assert.That(match.Snapshot.Phase, Is.EqualTo(ArcadePhase.Finished));
        Assert.That(match.Snapshot.Finish, Is.EqualTo(ArcadeFinish.CooperativeCrash));
        Assert.That(match.Snapshot.WinnerId, Is.Null);
        Assert.That(match.Snapshot.Fields[0].Snakes[1].Active, Is.True);
    }

    [Test]
    public void RunningOutOfTimeEndsTheCooperativeRoundWithoutAnIndividualWinner()
    {
        var options = Coop with { RoundSeconds = 15, AccelerationPerFruitMilliseconds = 0 };
        // Еда между двумя маршрутами: игроки смогут ездить до самого конца раунда.
        var match = Enumerable.Range(0, 100).Select(seed => new ArcadeMatch(options, seed))
            .First(candidate => candidate.Snapshot.Fields[0].Fruit!.Value.Cell.Column is 11 or 12);
        match.Start();
        for (int step = 0; step < 82; step++)
        {
            var field = match.Snapshot.Fields[0];
            TurnAtCorners(match, field.Snakes[0], 2, 10, 9, 14);
            TurnAtCorners(match, field.Snakes[1], 13, 22, 2, 6);
            match.Advance(185);
        }

        Assert.That(match.Snapshot.Finish, Is.EqualTo(ArcadeFinish.TimeUp));
        Assert.That(match.Snapshot.WinnerId, Is.Null);
        Assert.That(match.Snapshot.CooperativeFruits, Is.Zero);
        Assert.That(match.Snapshot.Fields[0].Snakes.All(snake => snake.Active), Is.True);
    }

    [Test]
    public void ACooperativeRoundIsNotATournamentRound() =>
        Assert.That(() => new ArcadeTournament(Coop, 2), Throws.ArgumentException);

    [Test]
    public void ReplayKeepsSpeedAndTheTeamResultAfterReloadingHistory()
    {
        var options = Coop with { Columns = 12, Rows = 12, StartSpeedPercent = 135, AccelerationPerFruitMilliseconds = 19 };
        var match = FindFruitBesideFirstPlayer(options);
        match.Start();
        match.Advance(options.InitialStepMilliseconds);
        Assert.That(match.Snapshot.CooperativeFruits, Is.EqualTo(1));
        Assert.That(match.Snapshot.Fields[0].Snakes[0].StepIntervalMilliseconds, Is.EqualTo(options.InitialStepMilliseconds - 19));
        Assert.That(match.Snapshot.Fields[0].Snakes[1].StepIntervalMilliseconds, Is.EqualTo(options.InitialStepMilliseconds));
        Assert.That(match.TryTurn(2, Direction.Up), Is.True);
        match.Advance(20_000);
        var record = match.CreateReplay(DateTimeOffset.UnixEpoch)!;
        UseHistory((path, store) =>
        {
            store.Append(record);
            var saved = new ArcadeReplayStore(path).Load().Single();
            var replay = new ArcadeReplayPlayer(saved);
            replay.Advance(20_000);

            Assert.That(replay.IsComplete, Is.True);
            Assert.That(saved.Options, Is.EqualTo(match.Snapshot.Options));
            Assert.That(replay.PositionMilliseconds, Is.EqualTo(record.DurationMilliseconds));
            Assert.That(replay.Snapshot.CooperativeFruits, Is.EqualTo(record.CooperativeFruits));
            Assert.That(replay.Snapshot.Finish, Is.EqualTo(ArcadeFinish.CooperativeCrash));
        });
    }

    [Test]
    public void HistoryKeepsTheExactLargeTargetAndStillReadsRecordsWithoutATarget()
    {
        BigInteger goal = BigInteger.Pow(10, 90) + 71;
        var match = new ArcadeMatch(Coop with { CooperativeTargetPoints = goal }, 31);
        match.Start();
        match.Advance(20_000);
        var current = match.CreateReplay(DateTimeOffset.UnixEpoch)!;
        // Запись прежнего кооператива не содержит цели: она до сих пор считает 12 плодов.
        var old = new ArcadeMatch(Coop, 42, recordInputs: true);
        old.Start();
        old.Advance(20_000);
        var legacy = old.CreateReplay(DateTimeOffset.UnixEpoch)!;

        UseHistory((path, store) =>
        {
            store.Append(current);
            store.Append(legacy);
            var history = new ArcadeReplayStore(path).Load();
            var saved = history.Single(item => item.Id == current.Id);
            var savedLegacy = history.Single(item => item.Id == legacy.Id);

            Assert.That(saved.Options.CooperativeTargetPoints, Is.EqualTo(goal));
            Assert.That(savedLegacy.Options.CooperativeTargetPoints, Is.Null);
            foreach (var item in history)
            {
                var replay = new ArcadeReplayPlayer(item);
                replay.Advance(20_000);
                Assert.That(replay.Snapshot.Finish, Is.EqualTo(item.Finish));
                Assert.That(replay.PositionMilliseconds, Is.EqualTo(item.DurationMilliseconds));
            }
        });
    }

    [Test]
    public void OlderHistoryWithoutSpeedSettingsReplaysAtItsOriginalSpeed()
    {
        var match = new ArcadeMatch(Coop with { Mode = ArcadeMode.Practice }, 29);
        match.Start();
        match.Advance(20_000);
        var record = match.CreateReplay(DateTimeOffset.UnixEpoch)!;
        UseHistory((path, store) =>
        {
            store.Append(record);
            var document = JsonNode.Parse(File.ReadAllText(path))!;
            var older = document["matches"]![0]!.AsObject();
            older.Remove("cooperativeFruits");
            var options = older["options"]!.AsObject();
            options.Remove("startSpeedPercent");
            options.Remove("accelerationPerFruitMilliseconds");
            File.WriteAllText(path, document.ToJsonString());

            var saved = store.Load().Single();
            var replay = new ArcadeReplayPlayer(saved);
            replay.Advance(20_000);
            Assert.That(saved.Options.StartSpeedPercent, Is.EqualTo(100));
            Assert.That(saved.Options.AccelerationPerFruitMilliseconds, Is.EqualTo(7));
            Assert.That(replay.IsComplete, Is.True);
            Assert.That(replay.PositionMilliseconds, Is.EqualTo(record.DurationMilliseconds));
        });
    }

    private static ArenaSnake TestSnake(int id) => new(id, false, [new(3, id), new(2, id), new(1, id)], Direction.Right);

    private static ArcadeMatch FindFruitBesideFirstPlayer(ArcadeOptions options) =>
        Enumerable.Range(0, 4_096).Select(seed => new ArcadeMatch(options, seed)).First(candidate =>
        {
            ArcadeFieldSnapshot field = candidate.Snapshot.Fields[0];
            return field.Fruit?.Cell == ArcadeGrid.Step(field.Snakes[0].Body[0], Direction.Right);
        });

    private static void Eat(ArenaSnake snake, int count, bool golden)
    {
        for (int i = 0; i < count; i++)
        {
            Cell next = ArcadeGrid.Step(snake.Head, Direction.Right);
            snake.Move(next, Direction.Right, new ArcadeFruit(next, golden), snake.NextStep);
        }
    }

    private static void TurnAtCorners(ArcadeMatch match, ArcadeSnakeSnapshot snake, int left, int right, int top, int bottom)
    {
        Cell head = snake.Body[0];
        if (snake.Heading == Direction.Right && head.Column == right) match.TryTurn(snake.Id, Direction.Down);
        else if (snake.Heading == Direction.Down && head.Row == bottom) match.TryTurn(snake.Id, Direction.Left);
        else if (snake.Heading == Direction.Left && head.Column == left) match.TryTurn(snake.Id, Direction.Up);
        else if (snake.Heading == Direction.Up && head.Row == top) match.TryTurn(snake.Id, Direction.Right);
    }

    private static void UseHistory(Action<string, ArcadeReplayStore> check)
    {
        string folder = Path.Combine(Path.GetTempPath(), $"snake-coop-{Guid.NewGuid():N}");
        string path = Path.Combine(folder, "arcade-history.json");
        try { check(path, new ArcadeReplayStore(path)); }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
    }
}
