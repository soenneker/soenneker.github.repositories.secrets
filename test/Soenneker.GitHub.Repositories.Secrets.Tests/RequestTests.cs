using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using System.Linq;

namespace Soenneker.GitHub.Repositories.Secrets.Tests;

public sealed class RequestTests
{
    [Test]
    public async Task Exact_total_stops_on_a_full_page(CancellationToken cancellationToken)
    {
        string page = "{\"total_count\":100,\"secrets\":[" + string.Join(",", Enumerable.Repeat("{}", 100)) + "]}";
        using var client = new LocalGitHubClient(_ => page);
        var util = new GitHubRepositoriesSecretsUtil(NullLogger<GitHubRepositoriesSecretsUtil>.Instance, client);
        var repo = await util.GetAll("owner", "repo", cancellationToken);
        var organization = await util.GetOrganization("owner", "repo", cancellationToken);
        if (repo.Count != 100 || organization.Count != 100 || client.Calls != 2)
            throw new InvalidOperationException("Expected one request per list.");
    }
}
