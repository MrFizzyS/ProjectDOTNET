using Pulumi;
using Keycloak = Pulumi.Keycloak;

public static class KeycloakFactory
{
    public static Keycloak.OpenId.Client ResourceServer(
        this Keycloak.Realm realm, string clientId, CustomResourceOptions opts) =>
        new(clientId, new Keycloak.OpenId.ClientArgs
        {
            RealmId = realm.Id,
            ClientId = clientId,
            Name = clientId,
            Enabled = true,
            AccessType = "CONFIDENTIAL",
            ServiceAccountsEnabled = true,
            Authorization = new Keycloak.OpenId.Inputs.ClientAuthorizationArgs
            {
                PolicyEnforcementMode = "ENFORCING",
                AllowRemoteResourceManagement = true
            }
        }, opts);

    public static Keycloak.OpenId.Client AuthCodeClient(
        this Keycloak.Realm realm, string clientId, string[] redirectUris, CustomResourceOptions opts) =>
        new(clientId, new Keycloak.OpenId.ClientArgs
        {
            RealmId = realm.Id,
            ClientId = clientId,
            Name = clientId,
            Enabled = true,
            AccessType = "PUBLIC",
            StandardFlowEnabled = true,
            DirectAccessGrantsEnabled = true,
            PkceCodeChallengeMethod = "S256",
            ValidRedirectUris = redirectUris,
            WebOrigins = new[] { "+" }
        }, opts);

    public static Keycloak.OpenId.Client ServiceClient(
        this Keycloak.Realm realm, string clientId, CustomResourceOptions opts) =>
        new(clientId, new Keycloak.OpenId.ClientArgs
        {
            RealmId = realm.Id,
            ClientId = clientId,
            Name = clientId,
            Enabled = true,
            AccessType = "CONFIDENTIAL",
            ServiceAccountsEnabled = true,
            StandardFlowEnabled = false
        }, opts);
}