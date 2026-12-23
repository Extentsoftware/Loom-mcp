namespace Loom.Mcp.Host.Insights;

/// <summary>Plain-English meanings for the words the catalogue and the chat use. Only generic terms, nothing about house-specific names.</summary>
public static class Glossary
{
    public static IReadOnlyList<GlossaryTerm> Terms { get; } =
    [
        new("Pod", "One running copy of a service inside Kubernetes. A repo can deploy several pods (for example an API and a worker)."),
        new("Deployment unit", "One separately deployed thing built from a repo: an API pod, a worker, a cron job, a container instance or a function. Shown as 'units' on a repo."),
        new("Helm chart", "The Kubernetes packaging for a service. A Chart.yaml in a repo is the main sign it runs on Kubernetes."),
        new("Cron job / job", "A Kubernetes or Azure workload that runs on a schedule or once, then stops, instead of serving requests all day."),
        new("Azure Container Instance / Container App", "Azure ways to run a container without Kubernetes. The scan spots them from pipeline steps."),
        new("Azure Function", "A small piece of code Azure runs on demand, triggered by a timer, queue message or HTTP call. Recognised by host.json."),
        new("API: external vs internal", "External endpoints are called from outside the platform (browsers, other companies). Internal endpoints are called pod to pod inside it. The scan tells them apart from the route, file or controller name, so treat it as a strong hint."),
        new("Micro-frontend (MFE) / UI", "A browser application, or a piece of one. It calls back-end APIs, which the scan finds in its config files."),
        new("BFF (backend for frontend)", "An API built for one specific UI that gathers data from several other services."),
        new("Service link", "A URL in configuration that points at another service. When the URL is matched to a repo the link shows the target; when not, it is left unmatched rather than guessed."),
        new("Service Bus topic", "A named channel on Azure Service Bus. Publishers send messages to a topic; each interested service reads them through its own subscription."),
        new("Subscription", "A consumer's own queue of the messages sent to a topic. Two services on one topic with different subscriptions each get every message."),
        new("Message type", "The class a message is sent as (for example SomethingHappenedEvent). The topic is where it travels, the message type is what it contains."),
        new("Publisher / consumer", "A publisher sends messages; a consumer receives them. 'Probable publisher' means the repo names the topic in config and publishes in code, but the scan could not tie the two together."),
        new("Stored procedure / table", "Database objects. 'owns' means the db-* repo whose migrations create the object; read, write and exec say how other repos use it."),
        new("Elasticsearch index", "A searchable collection of documents in Elasticsearch, like a table in a search engine."),
        new("Cosmos DB container", "A collection of JSON documents inside a Cosmos database."),
        new("Gateway path", "The first part of a URL (/billing-api/...) that tells the API gateway which service to send a request to."),
        new("CODEOWNERS", "A file that names who owns code. The catalogue shows owners from it when a repo has one."),
        new("Static analysis", "The catalogue reads code and config without running anything. It is good at what is written down and blind to what is built at run time."),
    ];

    public static string ForPrompt() => string.Join('\n', Terms.Select(t => $"- {t.Term}: {t.Meaning}"));
}
