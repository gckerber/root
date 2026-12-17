// infrastructure/main.bicepparam
using './main.bicep'

param environment = 'prod'
param location = 'eastus2'
param adminEmail = 'admin@saintlouisvilleohio.gov'
param contactEmail = 'info@saintlouisvilleohio.gov'
// uniqueSuffix is pinned in main.bicep to the live resources' suffix — do not change it
