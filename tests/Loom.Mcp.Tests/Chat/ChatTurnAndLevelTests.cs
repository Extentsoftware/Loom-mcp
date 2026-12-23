using Loom.Mcp.Host.Chat;
using Loom.Mcp.Host.Insights;
using FluentAssertions;

namespace Loom.Mcp.Tests.Chat;

public class ChatTurnAndLevelTests
{
    [Fact]
    public void Follow_up_block_becomes_buttons_and_is_hidden_from_the_displayed_answer()
    {
        var turn = new ChatTurn("assistant")
        {
            Text = "The answer.\n\n```followups\n- Who calls billing-api?\nWhat does the worker do?\n```",
        };

        turn.DisplayText.Should().Be("The answer.");
        turn.Followups.Should().Equal("Who calls billing-api?", "What does the worker do?");
    }

    [Fact]
    public void A_half_streamed_follow_up_block_is_hidden_but_gives_no_buttons_yet()
    {
        var turn = new ChatTurn("assistant") { Text = "Answer text\n\n```followups\nWho ca" };

        turn.DisplayText.Should().Be("Answer text");
        turn.Followups.Should().BeEmpty();
    }

    [Fact]
    public void Level_changes_what_the_model_sees_and_standard_leaves_the_question_alone()
    {
        ChatLevel.Decorate("who calls x?", ChatLevel.Standard).Should().Be("who calls x?");
        ChatLevel.Decorate("who calls x?", ChatLevel.Starter).Should().StartWith("who calls x?").And.Contain("new starter");
        ChatLevel.Decorate("who calls x?", ChatLevel.Expert).Should().Contain("expert");
        ChatLevel.IsKnown("nonsense").Should().BeFalse();
    }

    [Fact]
    public void The_prompt_carries_the_glossary_and_the_follow_up_rule()
    {
        CatalogueChatPrompt.Instructions.Should().Contain(Glossary.Terms[0].Term).And.Contain("followups").And.Contain("catalogue_get_impact");
        CatalogueChatPrompt.Instructions.Should().NotContain("{GLOSSARY}");
    }
}
