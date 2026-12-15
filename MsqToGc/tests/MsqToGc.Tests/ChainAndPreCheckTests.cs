using MsqToGc.Shared;

namespace MsqToGc.Tests;

public class ChainAndPreCheckTests
{
    [Fact]
    public void ChainKeepsOneCityAndMergesClassBranches()
    {
        var nodes = new[]
        {
            new QuestNode(1, "来訪A", 1, true, []),
            new QuestNode(2, "来訪B", 1, true, []),
            new QuestNode(3, "手引き", 1, true, [1]),
            new QuestNode(4, "手引き", 1, true, [1]),
            new QuestNode(5, "次", 4, false, [3, 4]),
            new QuestNode(6, "Bの道", 4, true, [2]),
            new QuestNode(7, "合流", 15, false, [5, 6]),
            new QuestNode(8, "目標", 20, true, [7]),
        }.ToDictionary(n => n.Id);

        var chain = QuestChain.Build(id => nodes.GetValueOrDefault(id), 1, 8);

        Assert.Equal(["来訪A", "手引き", "次", "合流", "目標"], chain.Select(s => s.Name));
        Assert.Equal([3, 4], chain[1].Ids);
    }

    private static string Config(int gc, string whitelist) => $$"""
        { "General": { "GrandCompany": {{gc}}, "CombatModule": 1, "UseEscToCancelQuesting": false },
          "Stop": { "Enabled": true, "QuestsToStopAfter": { "$type": "x", "$values": ["681"] }, "RemoveWhenCompleteConditionMet": false },
          "Duties": { "RunInstancedContentWithAutoDuty": true },
          "SinglePlayerDuties": { "RunSoloInstancesWithBossMod": true, "WhitelistedSinglePlayerDutyCfcIds": {{whitelist}} } }
        """;

    [Fact]
    public void PreCheckAcceptsTheExpectedSettings()
    {
        var result = PreCheckRules.CheckQuestionable(Config(1, "[313]"), "123", 681, limsa: true);
        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void PreCheckRejectsWrongGrandCompanyAndWarnsAboutVictory()
    {
        var result = PreCheckRules.CheckQuestionable(Config(2, "[]"), "123", 681, limsa: true);
        Assert.Single(result.Errors);
        Assert.Single(result.Warnings);
        Assert.Single(PreCheckRules.CheckQuestionable("{broken", "1", 681, true).Errors);
    }
}
