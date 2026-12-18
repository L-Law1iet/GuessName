using System.Text.Json.Serialization;

namespace Server.Contracts;

/// <summary>對是非題的回答。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<VoteAnswer>))]
public enum VoteAnswer
{
    Yes,
    No,

    /// <summary>看不懂問題，或不確定答案。</summary>
    Unclear,
}
