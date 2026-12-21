using Microsoft.Extensions.Logging;
using Microsoft.Kiota.Abstractions;
using Sodium;
using Soenneker.Extensions.Arrays.Bytes;
using Soenneker.Extensions.String;
using Soenneker.Extensions.Task;
using Soenneker.Extensions.ValueTask;
using Soenneker.GitHub.ClientUtil.Abstract;
using Soenneker.GitHub.OpenApiClient;
using Soenneker.GitHub.OpenApiClient.Models;
using Soenneker.GitHub.OpenApiClient.Repos.Item.Item.Actions.OrganizationSecrets;
using Soenneker.GitHub.OpenApiClient.Repos.Item.Item.Actions.Secrets;
using Soenneker.GitHub.OpenApiClient.Repos.Item.Item.Actions.Secrets.Item;
using Soenneker.GitHub.Repositories.Secrets.Abstract;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Soenneker.GitHub.Repositories.Secrets;

/// <inheritdoc cref="IGitHubRepositoriesSecretsUtil" />
public sealed class GitHubRepositoriesSecretsUtil : IGitHubRepositoriesSecretsUtil
{
    private readonly ILogger<GitHubRepositoriesSecretsUtil> _logger;
    private readonly IGitHubOpenApiClientUtil _gitHubClientUtil;

    public GitHubRepositoriesSecretsUtil(ILogger<GitHubRepositoriesSecretsUtil> logger, IGitHubOpenApiClientUtil gitHubClientUtil)
    {
        _logger = logger;
        _gitHubClientUtil = gitHubClientUtil;
    }

    public async ValueTask<List<ActionsSecret>> GetAll(string owner, string repo, CancellationToken cancellationToken = default)
    {
        try
        {
            GitHubOpenApiClient client = await _gitHubClientUtil.Get(cancellationToken).NoSync();

            List<ActionsSecret>? secrets = null;
            var page = 1;
            const int perPage = 100;

            var endpoint = client.Repos[owner][repo].Actions.Secrets;
            Action<RequestConfiguration<SecretsRequestBuilder.SecretsRequestBuilderGetQueryParameters>> configurePage = config =>
            {
                config.QueryParameters.Page = page;
                config.QueryParameters.PerPage = perPage;
            };

            while (true)
            {
                ActionsListRepoSecrets200Response? response = await endpoint.GetAsync(configurePage, cancellationToken).NoSync();

                if (response?.Secrets == null || response.Secrets.Count == 0)
                    break;

                if (secrets == null) secrets = response.Secrets;
                else secrets.AddRange(response.Secrets);

                if (response.Secrets.Count < perPage || response.TotalCount == secrets.Count)
                    break;

                page++;
            }

            return secrets ?? [];
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting secrets for repository {Owner}/{Repo}", owner, repo);
            throw;
        }
    }

    public async ValueTask<List<ActionsSecret>> GetOrganization(string owner, string repo, CancellationToken cancellationToken = default)
    {
        try
        {
            GitHubOpenApiClient client = await _gitHubClientUtil.Get(cancellationToken).NoSync();

            List<ActionsSecret>? secrets = null;
            var page = 1;
            const int perPage = 100;

            var endpoint = client.Repos[owner][repo].Actions.OrganizationSecrets;
            Action<RequestConfiguration<OrganizationSecretsRequestBuilder.OrganizationSecretsRequestBuilderGetQueryParameters>> configurePage = config =>
            {
                config.QueryParameters.Page = page;
                config.QueryParameters.PerPage = perPage;
            };

            while (true)
            {
                ActionsListRepoOrganizationSecrets200Response? response = await endpoint.GetAsync(configurePage, cancellationToken).NoSync();

                if (response?.Secrets == null || response.Secrets.Count == 0)
                    break;

                if (secrets == null) secrets = response.Secrets;
                else secrets.AddRange(response.Secrets);

                if (response.Secrets.Count < perPage || response.TotalCount == secrets.Count)
                    break;

                page++;
            }

            return secrets ?? [];
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting organization secrets for repository {Owner}/{Repo}", owner, repo);
            throw;
        }
    }

    public async ValueTask<ActionsSecret> GetAll(string owner, string repo, string name, CancellationToken cancellationToken = default)
    {
        try
        {
            GitHubOpenApiClient client = await _gitHubClientUtil.Get(cancellationToken).NoSync();
            return (await client.Repos[owner][repo].Actions.Secrets[name].GetAsync(cancellationToken: cancellationToken).NoSync())!;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting secret {Name} for repository {Owner}/{Repo}", name, owner, repo);
            throw;
        }
    }

    public async ValueTask<(string KeyId, string Key)> GetPublicKey(string owner, string repo, CancellationToken cancellationToken = default)
    {
        try
        {
            GitHubOpenApiClient client = await _gitHubClientUtil.Get(cancellationToken).NoSync();
            return await ReadPublicKey(client.Repos[owner][repo].Actions.Secrets, cancellationToken).NoSync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting public key for repository {Owner}/{Repo}", owner, repo);
            throw;
        }
    }

    private static async ValueTask<(string KeyId, string Key)> ReadPublicKey(SecretsRequestBuilder endpoint, CancellationToken cancellationToken)
    {
        ActionsPublicKey? response = await endpoint.PublicKey.GetAsync(cancellationToken: cancellationToken).NoSync();

        if (response?.KeyId == null || response.Key == null)
            throw new InvalidOperationException("GitHub did not return the repository secret encryption key.");

        return (response.KeyId, response.Key);
    }

    public async ValueTask CreateOrUpdate(string owner, string repo, string name, string value, CancellationToken cancellationToken = default)
    {
        try
        {
            GitHubOpenApiClient client = await _gitHubClientUtil.Get(cancellationToken).NoSync();
            var endpoint = client.Repos[owner][repo].Actions.Secrets;
            (string keyId, string publicKey) = await ReadPublicKey(endpoint, cancellationToken).NoSync();

            byte[] publicKeyBytes = publicKey.ToBytesFromBase64();

            byte[] encryptedBytes = SealedPublicKeyBox.Create(value.ToBytes(), publicKeyBytes);

            string encryptedValue = encryptedBytes.ToBase64String();

            cancellationToken.ThrowIfCancellationRequested();
            var requestBody = new ActionsCreateOrUpdateRepoSecretRequest
            {
                EncryptedValue = encryptedValue,
                KeyId = keyId
            };

            await endpoint[name].PutAsync(requestBody, cancellationToken: cancellationToken).NoSync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating/updating secret {Name} for repository {Owner}/{Repo}", name, owner, repo);
            throw;
        }
    }

    public async ValueTask Delete(string owner, string repo, string name, CancellationToken cancellationToken = default)
    {
        try
        {
            GitHubOpenApiClient client = await _gitHubClientUtil.Get(cancellationToken).NoSync();
            await client.Repos[owner][repo].Actions.Secrets[name].DeleteAsync(cancellationToken: cancellationToken).NoSync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting secret {Name} for repository {Owner}/{Repo}", name, owner, repo);
            throw;
        }
    }
}
