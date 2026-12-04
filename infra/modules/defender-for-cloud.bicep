// Microsoft Defender for Cloud pricing plans (specification section 10 hardening pass).
// These are a subscription-wide setting, not a resource-group-scoped resource - there is
// exactly one "SqlServers" plan, one "KeyVaults" plan, etc. per subscription, covering
// every resource of that type the subscription ever has, not just the ones this template
// deploys. That's why this lives in its own module deployed at subscription scope rather
// than alongside the resource-group-scoped resources in main.bicep.
//
// This is the same product line that detected the September 2026 Storm-3168 incident
// (a leaked service-principal secret used to attempt deletion of 100+ storage accounts) -
// enabling it costs nothing to author here and is a one-time, subscription-wide toggle for
// whoever actually deploys this.
targetScope = 'subscription'

var plans = [
  'SqlServers'
  'KeyVaults'
  'AppServices'
  'Arm'
  'StorageAccounts'
]

resource defenderPlans 'Microsoft.Security/pricings@2024-01-01' = [for plan in plans: {
  name: plan
  properties: {
    pricingTier: 'Standard'
  }
}]
