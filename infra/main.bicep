// Azure environment for CrossLedgerWeb (specification section 10, week 11 "Cloud deploy").
// Authored and syntax-validated (`az bicep build --file infra/main.bicep`) but never
// deployed from this repository - that needs the maintainer's own Azure subscription and
// is their call, not something to run automatically.
//
// Provisions only what the system actually needs to run what is already built:
//   - App Service Plan + App Service, hosting CrossLedgerWeb.Api
//   - Static Web App, hosting the Blazor WebAssembly frontend
//   - Azure SQL Server + Database, replacing LocalDB/the docker-compose sqlserver
//     container for a cloud deployment
//   - Key Vault, with the App Service's system-assigned managed identity granted the
//     "Key Vault Secrets User" role - integrates codelessly via App Service "Key Vault
//     references" (an app setting shaped @Microsoft.KeyVault(SecretUri=...)), so this
//     needs zero C# changes to start using
//   - Log Analytics Workspace + Application Insights - also codeless via the
//     APPLICATIONINSIGHTS_CONNECTION_STRING app setting and the App Service "Application
//     Insights" extension. Richer code-level telemetry (the
//     Microsoft.ApplicationInsights.AspNetCore package) would be a genuine follow-up, not
//     something this template should be mistaken for already providing.
//
// Deliberately NOT provisioned:
//   - Azure Cache for Redis - confirmed zero references to IDistributedCache or
//     StackExchange.Redis anywhere in src/. The docker-compose redis container is already
//     dead weight nothing connects to; carrying that into "real" cloud IaC would be the
//     same fake-for-show-resource problem avoided below for Functions and Service Bus.
//   - Azure Functions - no Functions-shaped workload exists in the code; the card
//     authorization expiry sweeper runs as an in-process BackgroundService.
//   - Service Bus - no messaging code exists anywhere in the codebase ("Microservices
//     concepts" is an aspirational CV-mapping line, not a built feature).

@description('Short name used to derive resource names, e.g. "dev", "prod".')
param environmentName string

@description('Azure region for every resource.')
param location string = resourceGroup().location

@description('SQL Server administrator login.')
@secure()
param sqlAdminLogin string

@description('SQL Server administrator password.')
@secure()
param sqlAdminPassword string

@description('Source IPs/CIDR ranges allowed to reach the API app directly. Empty (the default) leaves the app unrestricted at the network level - fill this in with the real office/VPN/CI ranges before any real deploy. Authored, never enforced by this repo: see this file\'s own header comment.')
param adminIpAllowList array = []

@description('Email address for the Application Insights alert action group. Empty (the default) deploys the action group with no receiver - fill this in before any real deploy, or alerts fire into nothing.')
param alertEmailAddress string = ''

var namePrefix = 'crossledger-${environmentName}'
var sqlServerName = '${namePrefix}-sql'
var sqlDatabaseName = 'CrossLedgerDatabase'
var appServicePlanName = '${namePrefix}-plan'
var apiAppName = '${namePrefix}-api'
var staticWebAppName = '${namePrefix}-web'
var keyVaultName = take('${namePrefix}-kv', 24)
var logAnalyticsName = '${namePrefix}-logs'
var appInsightsName = '${namePrefix}-insights'
var wafPolicyName = replace('${namePrefix}waf', '-', '')
var frontDoorProfileName = '${namePrefix}-fd'
var frontDoorEndpointName = '${namePrefix}-fd-endpoint'
var actionGroupName = '${namePrefix}-alerts'

// Translates adminIpAllowList into the shape Microsoft.Web/sites expects. An empty list
// (the default) produces an empty array, which Azure treats as "no restriction" - adding
// this parameter is additive, not a behavior change by itself.
var apiIpSecurityRestrictions = [for (ip, i) in adminIpAllowList: {
  ipAddress: ip
  action: 'Allow'
  priority: 100 + i
  name: 'allow-${i}'
}]

resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: logAnalyticsName
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
  }
}

resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: appInsightsName
  location: location
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logAnalytics.id
  }
}

resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: sqlServerName
  location: location
  properties: {
    administratorLogin: sqlAdminLogin
    administratorLoginPassword: sqlAdminPassword
    version: '12.0'
    minimalTlsVersion: '1.2'
    // A leaked connection string alone is useless once the server has no public
    // endpoint to connect to. This is the target state, not something that works the
    // moment it's deployed: reaching the server at all - including from the API App
    // Service above - then requires VNet integration on the App Service plus a private
    // endpoint on this server, neither of which this template provisions (that's real
    // networking cost/complexity the maintainer should set up deliberately, not
    // something to default into). Until that's built, flip this back to 'Enabled' and
    // rely on sqlAllowAzureServices below.
    publicNetworkAccess: 'Disabled'
  }
}

// CanNotDelete - the two resources an attacker (or a fat-fingered `az resource delete`)
// could do the most damage with: the database of record and the vault holding every
// other secret this system depends on. Scoped to the resource, so it doesn't block
// routine writes (config/firewall-rule/secret changes), only deletion of the resource
// itself.
resource sqlServerLock 'Microsoft.Authorization/locks@2020-05-01' = {
  scope: sqlServer
  name: 'crossledger-sql-no-delete'
  properties: {
    level: 'CanNotDelete'
    notes: 'Database of record - require a deliberate unlock before deletion.'
  }
}

// Microsoft Defender for SQL's alert policy - emails the subscription's account admins on
// anomalous activity (SQL injection, brute force, unusual data access) detected server-side,
// no extra resource (e.g. a storage account for raw scan output) required. Deliberately NOT
// pairing this with Microsoft.Sql/servers/vulnerabilityAssessments - that resource requires
// its own storage account to hold scan results, which this template doesn't otherwise need
// and isn't worth provisioning just for this, the same "don't add a resource nothing else
// uses" call already made for Redis/Functions/Service Bus above.
resource sqlSecurityAlertPolicy 'Microsoft.Sql/servers/securityAlertPolicies@2023-08-01-preview' = {
  parent: sqlServer
  name: 'Default'
  properties: {
    state: 'Enabled'
    emailAccountAdmins: true
  }
}

resource sqlDatabase 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sqlServer
  name: sqlDatabaseName
  location: location
  sku: {
    name: 'Basic'
    tier: 'Basic'
  }
}

// Inert while sqlServer.properties.publicNetworkAccess is 'Disabled' above - firewall
// rules only govern the public endpoint, which no longer exists. Left in place rather
// than removed so flipping publicNetworkAccess back to 'Enabled' (e.g. before private
// networking is built) immediately restores the same access this had before.
resource sqlAllowAzureServices 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = {
  parent: sqlServer
  name: 'AllowAzureServices'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: keyVaultName
  location: location
  properties: {
    sku: { family: 'A', name: 'standard' }
    tenantId: subscription().tenantId
    enableRbacAuthorization: true
  }
}

resource keyVaultLock 'Microsoft.Authorization/locks@2020-05-01' = {
  scope: keyVault
  name: 'crossledger-kv-no-delete'
  properties: {
    level: 'CanNotDelete'
    notes: 'Holds the SQL connection string and JWT signing key - require a deliberate unlock before deletion.'
  }
}

// Subscription-wide Defender for Cloud plans - see modules/defender-for-cloud.bicep for
// why this is a separate, subscription-scoped module rather than a resource here.
module defenderForCloud 'modules/defender-for-cloud.bicep' = {
  name: 'defenderForCloud'
  scope: subscription()
}

resource appServicePlan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: appServicePlanName
  location: location
  sku: {
    name: 'B1'
    tier: 'Basic'
  }
}

resource apiApp 'Microsoft.Web/sites@2023-12-01' = {
  name: apiAppName
  location: location
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: appServicePlan.id
    httpsOnly: true
    siteConfig: {
      netFrameworkVersion: 'v8.0'
      minTlsVersion: '1.2'
      ipSecurityRestrictions: apiIpSecurityRestrictions
      appSettings: [
        {
          name: 'ConnectionStrings__Default'
          value: '@Microsoft.KeyVault(VaultName=${keyVaultName};SecretName=SqlConnectionString)'
        }
        {
          // appsettings.json ships an empty placeholder ("") for this on purpose - dev
          // reads the real value from `dotnet user-secrets`. A real deploy from this
          // template must not inherit that empty string: an empty HMAC signing key
          // collapses JWT forging resistance to nothing. The secret itself (named
          // "JwtSigningKey") is never set by this template - it's generated once and
          // uploaded to the vault out-of-band, the same way SqlConnectionString is.
          name: 'Jwt__SigningKey'
          value: '@Microsoft.KeyVault(VaultName=${keyVaultName};SecretName=JwtSigningKey)'
        }
        {
          name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
          value: appInsights.properties.ConnectionString
        }
      ]
    }
  }
}

// "Key Vault Secrets User" - lets the API's managed identity read secrets (connection
// strings, provider API keys) without ever holding a vault access policy or a static key.
resource keyVaultSecretsUserRole 'Microsoft.Authorization/roleDefinitions@2022-04-01' existing = {
  scope: subscription()
  name: '4633458b-17de-408a-b874-0445c86b69e6'
}

resource apiAppKeyVaultAccess 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(keyVault.id, apiApp.id, keyVaultSecretsUserRole.id)
  scope: keyVault
  properties: {
    roleDefinitionId: keyVaultSecretsUserRole.id
    principalId: apiApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// Azure WAF, fronting the API app rather than existing as a dangling, unattached policy
// (the same "don't add a resource nothing else uses" discipline this file's header
// comment already applies to Redis/Functions/Service Bus) - every piece below exists
// only to give wafPolicy an actual request path to inspect: a minimal Front Door
// Standard profile whose one route proxies to the API app's own hostname.
resource wafPolicy 'Microsoft.Network/frontdoorwebapplicationfirewallpolicies@2022-05-01' = {
  name: wafPolicyName
  location: 'Global'
  sku: {
    name: 'Standard_AzureFrontDoor'
  }
  properties: {
    policySettings: {
      enabledState: 'Enabled'
      mode: 'Prevention'
    }
    managedRules: {
      managedRuleSets: [
        {
          ruleSetType: 'Microsoft_DefaultRuleSet'
          ruleSetVersion: '2.1'
          ruleSetAction: 'Block'
        }
        {
          ruleSetType: 'Microsoft_BotManagerRuleSet'
          ruleSetVersion: '1.0'
          ruleSetAction: 'Block'
        }
      ]
    }
  }
}

resource frontDoorProfile 'Microsoft.Cdn/profiles@2024-02-01' = {
  name: frontDoorProfileName
  location: 'Global'
  sku: {
    name: 'Standard_AzureFrontDoor'
  }
}

resource frontDoorEndpoint 'Microsoft.Cdn/profiles/afdEndpoints@2024-02-01' = {
  parent: frontDoorProfile
  name: frontDoorEndpointName
  location: 'Global'
  properties: {
    enabledState: 'Enabled'
  }
}

resource frontDoorOriginGroup 'Microsoft.Cdn/profiles/originGroups@2024-02-01' = {
  parent: frontDoorProfile
  name: 'api-origin-group'
  properties: {
    loadBalancingSettings: {
      sampleSize: 4
      successfulSamplesRequired: 3
    }
    healthProbeSettings: {
      probePath: '/'
      probeRequestType: 'HEAD'
      probeProtocol: 'Https'
      probeIntervalInSeconds: 60
    }
  }
}

resource frontDoorOrigin 'Microsoft.Cdn/profiles/originGroups/origins@2024-02-01' = {
  parent: frontDoorOriginGroup
  name: 'api-origin'
  properties: {
    hostName: apiApp.properties.defaultHostName
    originHostHeader: apiApp.properties.defaultHostName
    httpPort: 80
    httpsPort: 443
    priority: 1
    weight: 1000
  }
}

resource frontDoorRoute 'Microsoft.Cdn/profiles/afdEndpoints/routes@2024-02-01' = {
  parent: frontDoorEndpoint
  name: 'api-route'
  dependsOn: [
    frontDoorOrigin
  ]
  properties: {
    originGroup: {
      id: frontDoorOriginGroup.id
    }
    supportedProtocols: [ 'Https' ]
    patternsToMatch: [ '/*' ]
    forwardingProtocol: 'HttpsOnly'
    httpsRedirect: 'Enabled'
    linkToDefaultDomain: 'Enabled'
  }
}

resource frontDoorSecurityPolicy 'Microsoft.Cdn/profiles/securityPolicies@2024-02-01' = {
  parent: frontDoorProfile
  name: 'api-waf-association'
  properties: {
    parameters: {
      type: 'WebApplicationFirewall'
      wafPolicy: {
        id: wafPolicy.id
      }
      associations: [
        {
          domains: [
            { id: frontDoorEndpoint.id }
          ]
          patternsToMatch: [ '/*' ]
        }
      ]
    }
  }
}

// Alerting from day one (specification section 10 hardening pass). Scoped to what's
// already measurable from resources this template deploys - App Service's own HTTP
// metrics - rather than fabricating alerts against telemetry the app doesn't yet emit.
// Login-failure-spike and high-severity-fraud-flag alerts (the more interesting ones)
// need the app to emit queryable custom events/traces to Application Insights first -
// this file's own header comment already flags the richer
// Microsoft.ApplicationInsights.AspNetCore SDK integration as a genuine follow-up, not
// something to pretend is already wired here.
resource alertActionGroup 'Microsoft.Insights/actionGroups@2023-01-01' = {
  name: actionGroupName
  location: 'Global'
  properties: {
    groupShortName: 'cl-alerts'
    enabled: true
    emailReceivers: empty(alertEmailAddress) ? [] : [
      {
        name: 'primary'
        emailAddress: alertEmailAddress
        useCommonAlertSchema: true
      }
    ]
  }
}

resource http5xxAlert 'Microsoft.Insights/metricAlerts@2018-03-01' = {
  name: '${namePrefix}-http-5xx-burst'
  location: 'Global'
  properties: {
    severity: 1
    enabled: true
    scopes: [ apiApp.id ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT5M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          name: 'Http5xxBurst'
          metricName: 'Http5xx'
          metricNamespace: 'Microsoft.Web/sites'
          operator: 'GreaterThan'
          threshold: 20
          timeAggregation: 'Count'
          criterionType: 'StaticThresholdCriterion'
        }
      ]
    }
    actions: [
      { actionGroupId: alertActionGroup.id }
    ]
  }
}

resource staticWebApp 'Microsoft.Web/staticSites@2023-12-01' = {
  name: staticWebAppName
  location: location
  sku: {
    name: 'Free'
    tier: 'Free'
  }
  properties: {
    buildProperties: {
      appLocation: '/'
      outputLocation: 'wwwroot'
    }
  }
}

output apiHostname string = apiApp.properties.defaultHostName
output apiFrontDoorHostname string = frontDoorEndpoint.properties.hostName
output staticWebAppHostname string = staticWebApp.properties.defaultHostname
output sqlServerFqdn string = sqlServer.properties.fullyQualifiedDomainName
output keyVaultUri string = keyVault.properties.vaultUri
output appInsightsConnectionString string = appInsights.properties.ConnectionString
