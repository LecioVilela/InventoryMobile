# InventoryMobile

Aplicativo .NET MAUI (.NET 10) para gerenciar o inventário. Consome a [InventoryAPI](../InventoryAPI). A interface é exclusivamente em inglês americano (en-US).

## Funcionalidades

- Login real contra a API, com validação da sessão em `GET /api/users/me` antes de abrir a Home.
- Navegação: após o login o app abre a **Home**, com saudação, atalhos para **Categories**, **Products**, **Stock** e **Suppliers**, alertas de estoque baixo e zerado e movimentações recentes quando disponíveis. O menu lateral (☰) oferece **Home**, **Categories**, **Products**, **Stock**, **Suppliers**, **Stock history** e **Sign out**. No iPhone, deslize para a direita nas telas principais para abrir o menu. Sair pede confirmação, apaga a sessão e volta ao login. A saudação usa `userName` de `GET /api/users/me`.
- Categorias: a tela **Categories** lista com paginação e filtros **All**, **Active** e **Inactive**, sem edição ao tocar nas linhas. **+ New category** cria; **Edit category** abre um seletor só com categorias ativas e depois o pop-up de edição (renomear ou desativar); categorias inativas têm o botão **Activate** na linha.
- Nome duplicado, ao criar ou renomear, mostra um alerta central e reabre o pop-up com o nome digitado.
- Validação do nome (até 80 caracteres) em tempo real nos pop-ups.
- Atualização da lista por gesto de puxar (iPhone) ou botão (desktop).
- Alterações de categorias usam `ETag` e `If-Match`: o app obtém a categoria e sua versão ao iniciar a edição e envia essa versão no `PUT` ou `PATCH`, detectando mudanças concorrentes. Em conflito de nome, é possível revisar o rascunho com a versão atual antes de salvar novamente.
- Produtos e fornecedores: listagem paginada, filtros por estado, criação, edição e alteração de estado. As duas listas aceitam busca por trecho do nome e os contadores acompanham a busca. Produtos podem ter estoque mínimo e um fornecedor opcional.
- Estoque: listagem, filtros de produtos sem estoque e com estoque baixo, registro de entradas, saídas e ajustes com motivo opcional de até 160 caracteres e histórico paginado geral ou por produto. **Adjust** recebe o saldo final contado. Uma redução exige produto desbloqueado e categoria ativa. Use **History** no cartão de estoque para consultar um produto.
- Home: a seção **Needs attention** aparece apenas quando há alertas. **Out of stock** (vermelho) indica saldo zero. **Low stock** (amarelo) indica saldo positivo menor ou igual ao mínimo cadastrado, inclusive em produtos bloqueados ou com categoria inativa. O mínimo não restringe saídas. Para liberar uma retirada de produto com categoria inativa, abra **Categories → Inactive** e toque em **Activate** na categoria. Bloqueios manuais exigem **Unblock** em **Products**. Os cartões mostram o estado do cadastro separado do saldo. Cada seção permite repetir a consulta que falhou.

- Cadastro em **Create account** na tela de login real. A API responde da mesma maneira para um e-mail novo ou já cadastrado. Depois da confirmação, use **Back to sign in**.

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

Suba a API antes (veja o README da InventoryAPI; HTTPS local em `https://localhost:7081`). A API deve estar atualizada e suas migrations aplicadas no ambiente autorizado antes de usar os novos campos, alertas e histórico.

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

## Roteiro de validação do estoque local

Use o ambiente Local e o login Real dos comandos acima. A API de desenvolvimento deve responder em https://localhost:7081/health/ready. A interface permanece em inglês americano independentemente do idioma do dispositivo.

1. Em uma conta de teste, crie um fornecedor e um produto com mínimo 10. Vincule o fornecedor. No módulo de insumos e compras, abra All items, Details and actions e Configure item. Marque Supply, informe SKU, unidade e máximo 50. Mantenha segurança e prazo em zero.
2. Registre uma entrada de 5. Confira a sugestão de 45. Gere um rascunho e verifique que a sugestão já considera o pedido em aberto. Passe por PendingApproval, Approved e Ordered. Receba 10. O saldo deve ser 15 e devem faltar 35 no pedido.
3. Registre consumo de duas unidades com setor e motivo. Verifique saldo 13 e histórico. Se a conexão cair na tela Stock, guarde a solicitação sem confirmação e use Pending na mesma conta e equipe. Confira o histórico antes de descartar uma solicitação local.
4. Em logística, aloque 7 unidades em um lote e reserve 3. Tente transferir 5 e depois 4. Apenas a segunda operação deve ser aceita. Confira se o saldo total permanece 13. Unidades alocadas devem sair pelo lote ou voltar ao saldo livre antes de uma retirada genérica.
5. Registre uma contagem, movimente o produto e tente aprovar a contagem anterior. Solicite recontagem quando a versão mudar. Confira o evento na auditoria.
6. Em relatórios, exporte o estoque em PDF, XLSX e CSV. A importação cria produtos novos com Name e Minimum opcional. Fotos e anexos são locais. Compartilhar um arquivo é uma ação explícita do usuário.
7. Em perfil e equipe, convide outra conta cadastrada e aceite pela conta convidada. Teste a mudança de estoque e confirme que Viewer não grava e Operator não aprova compras. Volte a My inventory antes de administrar a equipe.
8. Valide o código de recuperação antes de perder acesso. Gere o código com a senha atual, armazene-o em local seguro e use-o no login. A validade máxima é de 30 dias. Uma troca de senha invalida o código.

Para Android, use a opção -p:EnableAndroid=true e o alvo net10.0-android depois de preparar o SDK e aceitar as licenças aplicáveis. A instalação neste Mac parou no aceite. A URL localhost do perfil Local precisa apontar para uma API acessível com HTTPS confiável no dispositivo ou emulador.
