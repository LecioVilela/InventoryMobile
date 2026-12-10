# InventoryMobile

Aplicativo .NET MAUI (.NET 10) para gerenciar o inventário. Consome a [InventoryAPI](../InventoryAPI). A interface é toda em inglês.

## Funcionalidades

- Login real contra a API, com validação da sessão em `GET /api/users/me` antes de abrir a Home.
- Navegação: após o login o app abre a **Home** (saudação `Welcome, <nome>`, contadores de categorias ativas e inativas e atalhos dos módulos: **Categories** ativo; **Products**, **Stock** e **Suppliers** como "Coming soon"). O menu lateral (☰) tem **Home**, **Categories** e **Sign out**, que pede confirmação, apaga a sessão e volta ao login. O menu não aparece na tela de login e já está pronto para receber novos módulos. A saudação usa `userName` de `GET /api/users/me` e os contadores usam `GET /api/categories/summary`; se algum falhar (por exemplo, API ainda sem essas rotas), a Home mostra `Welcome` e `--`.
- Categorias: a tela **Categories** lista com paginação e filtros **All**, **Active** e **Inactive**, sem edição ao tocar nas linhas. **+ New category** cria; **Edit category** abre um seletor só com categorias ativas e depois o pop-up de edição (renomear ou desativar); categorias inativas têm o botão **Activate** na linha.
- Nome duplicado, ao criar ou renomear, mostra um alerta central e reabre o pop-up com o nome digitado.
- Validação do nome (até 80 caracteres) em tempo real nos pop-ups.
- Atualização da lista por gesto de puxar (iPhone) ou botão (desktop).
- Alterações usam `ETag` e `If-Match`: o app lê o ETag com `GET /api/categories/{id}` antes de cada `PUT` ou `PATCH`.

Pendente: tela de cadastro (já existe o `SignupRepository`).

## Plataformas

| Plataforma | Estado |
| --- | --- |
| Mac Catalyst | Validado ao vivo com a API local |
| iOS Simulator (iPhone 17) | Validado ao vivo (login e lista) |
| Azure, Windows | Ainda não validados de ponta a ponta |

## Estrutura

| Pasta | Conteúdo |
| --- | --- |
| `Views/` | Páginas e pop-ups XAML |
| `ViewModels/` | Lógica de tela (CommunityToolkit.Mvvm) |
| `Repositories/` | Acesso à API (`Categories`, `Login`, `Signup`, `Users`) |
| `Services/` | Sessão e `AuthenticatedApiClient` (Flurl, envia o Bearer) |
| `Models/`, `Contracts/`, `Helpers/` | DTOs, contratos e configuração da API |
| `tests/InventoryMobile.Tests/` | Testes unitários (NUnit) |

## Configuração do build

| Propriedade | Valores | Padrão |
| --- | --- | --- |
| `InventoryApiEnvironment` | `Azure`, `Local` | `Azure` |
| `InventoryLoginMode` | `Real`, `Mock` (só em Debug) | `Real` |

Em **Local + Debug + Real** o token fica em memória e a sessão termina ao fechar o app. Azure e Release usam `SecureStorage`.

## Executar

Suba a API antes (veja o README da InventoryAPI; HTTPS local em `https://localhost:7081`).

Mac Catalyst:

```zsh
dotnet build InventoryMobile.csproj -f net10.0-maccatalyst -c Debug \
  -p:RuntimeIdentifier=maccatalyst-arm64 \
  -p:InventoryApiEnvironment=Local -p:InventoryLoginMode=Real &&
open "bin/Debug/net10.0-maccatalyst/maccatalyst-arm64/InventoryMobile.app"
```

iOS Simulator:

```zsh
dotnet build InventoryMobile.csproj -f net10.0-ios -c Debug \
  -p:RuntimeIdentifier=iossimulator-arm64 \
  -p:InventoryApiEnvironment=Local -p:InventoryLoginMode=Real \
  -p:CodesignEntitlements=
xcrun simctl install booted bin/Debug/net10.0-ios/iossimulator-arm64/InventoryMobile.app
xcrun simctl launch booted com.companyname.inventorymobile
```

Se o simulador acusar erro de TLS, instale a confiança do certificado de desenvolvimento no iPhone virtual (`dotnet dev-certs https --export-path ... --format PEM` e `xcrun simctl keychain <udid> add-root-cert ...`).

## Testes

```zsh
cd tests/InventoryMobile.Tests && dotnet test
```

O projeto de testes compila os fontes testados por link, pois o app só tem alvos de plataforma. O `InventoryMobile.csproj` exclui `tests\**` da compilação do app.
