# Leituras da bancada pelo Firestore

Integração preparada para o projeto `petrosync`, banco `(default)` e subcoleção
`dispositivos/esp32-01/leituras`. O documento pai `esp32-01` pode não existir;
a consulta usa diretamente o caminho da subcoleção mostrado no console.

Cada documento representa uma medição imutável, com estes campos:

| Campo | Tipo no Firestore | Uso |
| --- | --- | --- |
| `temperaturaC` | número | Temperatura em °C |
| `correnteA` | número | Corrente elétrica em A |
| `registradoEm` | timestamp | Horário da medição, preservado em UTC no SQL |

## Funcionamento

- Simulação ligada: gera dados das máquinas demonstrativas, sem consultar o Firestore.
- Simulação desligada: consulta o Firestore imediatamente após o ciclo em andamento
  e depois a cada aproximadamente 5 segundos, sem sobrepor ciclos.
- O cadastro `Bancada ESP32`, tag `BANCADA-ESP32-01`, é criado na inicialização,
  com Temperatura e Corrente elétrica. Não representa uma máquina industrial 3D.
- Não há limites inventados: inicialmente esses dois parâmetros não emitem alertas
  por limite. Para habilitá-los, use **Parâmetros > Editar**, informe os limites e
  marque **Emitir alertas por limites**. Os limites dos parâmetros antigos continuam ativos.
- As unidades da bancada devem permanecer °C e A. Uma unidade incompatível interrompe
  a importação, evitando interpretar Celsius como Fahrenheit ou ampères como outra unidade.
- Dados importados recebem `Simulada = false`. Uma chave única derivada do projeto,
  banco, caminho do documento e campo impede duplicatas, inclusive após reinícios.
- Os dois campos são gravados juntos em uma transação. O SQL Server serializa
  importações concorrentes com `sp_getapplock` e verifica novamente as chaves.
- Na primeira conexão são trazidos os últimos 100 documentos, em ordem cronológica.
  Depois, a consulta parte da última medição persistida, com sobreposição de 60 segundos,
  e pagina todos os documentos seguintes. Horários iguais são desempatados pelo documento.
- Use `registradoEm` como horário crescente de registro, preferencialmente timestamp
  do servidor. Documentos inseridos tardiamente com horário anterior à janela de
  sobreposição e alterações em documentos já importados não são sincronizados.
  Importação integral ou correção retroativa de histórico são operações separadas.
- Campos ausentes/não numéricos ou timestamp inválido interrompem o ciclo e aparecem
  nos logs. Não se troca uma leitura inválida por zero. Corrija o documento de origem.
- Anomalias estatísticas usam somente o histórico da mesma origem. Leituras atrasadas
  entram no histórico, mas não reabrem/normalizam alertas atuais.
- Nos sensores reais, uma nova medição abaixo do limite confirma a normalização.
  Encerrar uma OS não modifica nem normaliza automaticamente um sensor físico.
- A faixa no topo informa a fonte, a última consulta bem-sucedida e a última medição.
  Medições com mais de 20 segundos são indicadas como desatualizadas. Falha na nuvem
  mantém o último dado, sem retornar automaticamente à simulação.

## Executar no computador

Instale o Google Cloud CLI, caso ainda não esteja disponível, e autentique uma conta
com permissão de leitura do Firestore no projeto `petrosync`:

```powershell
gcloud auth application-default login
gcloud auth application-default set-quota-project petrosync
```

O segundo comando exige permissão para usar o projeto de quota. O login usado pela
CLI (`gcloud auth login`) sozinho não configura as credenciais ADC da aplicação.
Não copie tokens ou chaves privadas para o repositório ou para o chat.

Na raiz do repositório:

```powershell
dotnet run --project ProjetoIntegrador-Petroleo/ProjetoIntegrador-Petroleo.csproj
```

O projeto usa o SQL Server LocalDB configurado em `appsettings.json` e aplica migrations
na inicialização, como já fazia. Faça login como Engenheiro ou Gestor e desligue a
simulação no menu. No dashboard, selecione a temperatura ou corrente da Bancada ESP32.
No Histórico, escolha o período correspondente aos registros existentes na nuvem.

## Executar no Cloud Run

1. Publique o código e o `wwwroot/dist` recompilado. A migration `LeiturasFirestore`
   acrescenta duas colunas/índices às leituras e o campo de ativação dos limites.
2. Confira qual **conta de serviço de execução** está associada ao serviço do Cloud Run.
   Ela é diferente da conta que o GitHub Actions pode usar para publicar.
3. Essa conta precisa de leitura no Firestore do projeto `petrosync`.
   O papel predefinido **Cloud Datastore Viewer** (`roles/datastore.viewer`) atende
   ao coletor. Bibliotecas de servidor usam IAM; não é necessário abrir as regras
   do Firestore para acesso público. Não é necessária chave JSON dentro do container.
4. Para coletar sem usuários conectados, configure CPU disponível fora das requisições
   (cobrança por instância) e ao menos uma instância mínima. Isso altera o custo.
5. Nesta versão, mantenha uma única instância servindo tráfego. O seletor de simulação
   e o SignalR continuam locais ao processo. O bloqueio SQL evita duplicatas da importação,
   mas não sincroniza o modo entre instâncias. Distribuição de modo, simulador e mensagens
   exige trabalho adicional antes de habilitar múltiplas instâncias.

As opções ficam na seção `Firestore` de `appsettings.json`. No Cloud Run, podem ser
sobrescritas por variáveis como `Firestore__ProjetoId`, `Firestore__BancoId` e
`Firestore__DispositivoId`. `Simulador__Ativo=false` inicia diretamente com dados da nuvem.
`Firestore__Ativo=false` desativa a coleta e a criação automática da bancada.

## Verificação

```powershell
dotnet test PetroSync.Tests/PetroSync.Tests.csproj
```

Teste adicional de migration e concorrência em banco LocalDB temporário:

```powershell
$env:PETROSYNC_TEST_SQLSERVER = '1'
dotnet test PetroSync.Tests/PetroSync.Tests.csproj
```

O banco temporário é removido ao terminar. Os testes não acessam nem alteram o Firestore.
A conexão real depende das credenciais e permissões dos ambientes acima.

## Referências

- [Biblioteca oficial .NET](https://docs.cloud.google.com/dotnet/docs/reference/Google.Cloud.Firestore/latest)
- [Autenticação local com ADC](https://docs.cloud.google.com/docs/authentication/set-up-adc-local-dev-environment)
- [Permissões IAM do Firestore](https://docs.cloud.google.com/firestore/native/docs/security/iam)
- [Identidade do serviço Cloud Run](https://docs.cloud.google.com/run/docs/configuring/services/service-identity)
- [Execução em segundo plano no Cloud Run](https://docs.cloud.google.com/run/docs/configuring/billing-settings)
