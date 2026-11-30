# X-Race

Jogo de corrida arcade em 3D, em terceira pessoa, desenvolvido em **Unity 6.3 LTS** para a disciplina de Desenvolvimento de Jogos (UNITRI). O jogador escolhe carro, pista, número de voltas, quantidade de bots e dificuldade no menu e disputa a prova contra adversários controlados por IA.

> A documentação completa de design (conceito, regras, decisões, créditos) está no **GDD** do projeto.

## Sumário

- [Funcionalidades](#funcionalidades)
- [Controles](#controles)
- [Como executar](#como-executar)
- [Git LFS](#git-lfs)
- [Estrutura do projeto](#estrutura-do-projeto)
- [Scripts principais](#scripts-principais)
- [Pistas](#pistas)
- [Créditos](#créditos)
- [Autores](#autores)

## Funcionalidades

- Menu com seleção de carro (pré-visualização 3D), pista, voltas, bots e dificuldade (Fácil, Médio, Difícil)
- Grid de largada com semáforo e contagem regressiva sonora
- Bots com IA que seguem o traçado da pista (`AIPath`) e variam de habilidade conforme a dificuldade
- Voltas validadas por checkpoints na ordem correta, com linha de chegada
- Classificação em tempo real, tempo total, tempo e melhor volta, velocidade e minimapa
- Moedas colecionáveis geradas ao longo do traçado, com animação e pontuação no HUD
- Respawn do carro no último checkpoint (tecla `R`) e menu de pausa (`Esc`)
- Tela de resultado com vitória (1º lugar) ou derrota, e opção de correr de novo ou voltar ao menu
- Música de fundo (corrida, menu e pausa) e efeitos sonoros de motor, batida, semáforo, volta e chegada

## Controles

| Contexto | Tecla | Ação |
|---|---|---|
| Menu | `A` / `D` ou `←` / `→` | Trocar de carro |
| Menu | Mouse (botões − / +) | Ajustar pista, voltas, bots e dificuldade |
| Menu | `Enter` ou botão **CORRER** | Iniciar a corrida |
| Corrida | `W` / `S` ou `↑` / `↓` | Acelerar e frear/ré |
| Corrida | `A` / `D` ou `←` / `→` | Esterçar |
| Corrida | `R` | Reposicionar o carro no último checkpoint |
| Corrida | `Esc` | Pausar / continuar |
| Fim de corrida | `R` | Correr de novo |
| Fim de corrida | `M` ou `Esc` | Voltar ao menu |

## Como executar

### Requisitos

- [Unity Hub](https://unity.com/download)
- Unity **6.3 LTS (6000.3.22f1)**, com o módulo *Windows Build Support*
- [Git](https://git-scm.com/) e [Git LFS](https://git-lfs.com/)
- Espaço em disco: o projeto é grande (o cenário da garagem sozinho tem alguns GB)

### Passo a passo

1. Instale o Git LFS **antes** de clonar (uma única vez por máquina):

   ```bash
   git lfs install
   ```

2. Clone o repositório:

   ```bash
   git clone https://github.com/<usuario>/<repositorio>.git
   cd <repositorio>
   ```

   Se você clonou sem o Git LFS instalado, baixe os arquivos grandes depois com:

   ```bash
   git lfs pull
   ```

3. No Unity Hub, clique em **Add > Add project from disk** e selecione a pasta do projeto.
4. Abra o projeto com a versão **6000.3.22f1**. A primeira abertura demora, pois a pasta `Library` não é versionada e o Unity reimporta todos os assets.
5. Abra a cena **Menu** em `Assets/Scenes` e confirme em **File > Build Profiles** que as cenas do Menu e das pistas estão na lista.
6. Aperte **Play**, escolha as opções e clique em **CORRER** (ou `Enter`).

> Se os modelos, texturas ou áudios aparecerem quebrados (rosa ou vazios), os arquivos do LFS não foram baixados. Rode `git lfs pull`.

> Uma build executável é opcional.

## Git LFS

Os assets pesados (modelos, texturas, áudios, cenas grandes) são versionados com o **Git LFS** para não ultrapassar o limite de 100 MB por arquivo do GitHub. As regras ficam no arquivo `.gitattributes` na raiz. Exemplo do tipo de regra usada:

```gitattributes
*.fbx   filter=lfs diff=lfs merge=lfs -text
*.png   filter=lfs diff=lfs merge=lfs -text
*.tga   filter=lfs diff=lfs merge=lfs -text
*.psd   filter=lfs diff=lfs merge=lfs -text
*.wav   filter=lfs diff=lfs merge=lfs -text
*.mp3   filter=lfs diff=lfs merge=lfs -text
*.ogg   filter=lfs diff=lfs merge=lfs -text
```

Comandos úteis:

```bash
git lfs ls-files          # lista os arquivos rastreados pelo LFS
git lfs track             # mostra os padrões rastreados
git lfs pull              # baixa os arquivos reais do LFS
```

**Atenção aos limites do GitHub:** contas gratuitas têm uma cota limitada de armazenamento e de banda de download para LFS. Clonar o projeto inteiro pode consumir boa parte dela. Confira os limites atuais na [documentação do GitHub](https://docs.github.com/repositories/working-with-files/managing-large-files/about-storage-and-bandwidth-usage).

## Estrutura do projeto

```
Assets/
├── Packs/        # Assets de terceiros (carros, pistas, garagem, moedas)
├── Prefab/       # Prefabs do projeto (GoldCoin, RaceManager, LinhaChegada, RaceMusic...)
├── Resources/
├── Scenes/       # Menu e pistas
├── Scripts/      # Código C#
│   └── Editor/
├── Settings/
└── TutorialInfo/
```

Não versionados (ver `.gitignore`): `Library/`, `Temp/`, `Logs/`, `obj/`, `UserSettings/`.

## Scripts principais

| Script | Função |
|---|---|
| `CarController` | Controle do carro (jogador ou IA), reposicionamento e derrapagem |
| `CarAI` / `AIPath` | Bots que seguem o traçado da pista |
| `RaceManager` | Grid, semáforo, voltas, classificação, HUD, pausa e resultado |
| `Checkpoint` | Validação de voltas e linha de chegada |
| `CarCamera` | Câmera de terceira pessoa com efeito de velocidade |
| `CarAudio` | Som de motor e batidas |
| `MainMenu` / `RaceSettings` | Fluxo e escolhas do menu levadas à pista |
| `Minimap` / `MinimapLine` | Minimapa gerado a partir do traçado |
| `Coin` / `CoinSpawner` | Coleta e geração de moedas ao longo do `AIPath` |
| `PauseMusic` | Música durante a pausa |

## Pistas

| Pista | Tipo | Descrição |
|---|---|---|
| Oval | Circuito | Pista cartoon oval; o jogador completa N voltas |
| Estrada (Kajaman's Roads) | Ponto a ponto | Rodovia com largada e chegada em pontos distintos |

## Créditos

### Modelos, cenários e props (Unity Asset Store)

Licença: Standard Unity Asset Store EULA.

| Recurso | Publisher |
|---|---|
| [Gold Coins](https://assetstore.unity.com/packages/3d/props/gold-coins-1810) | Devtoid |
| [Kajaman's Roads – Free](https://assetstore.unity.com/packages/3d/environments/roadways/kajaman-s-roads-free-52628) | Kajaman |
| [Car garage shop – Game environment](https://assetstore.unity.com/packages/3d/environments/car-garage-shop-game-environment-353008) | Marpa Studio |
| [Racing Cars Pack 1](https://assetstore.unity.com/packages/3d/vehicles/land/racing-cars-pack-1-2195) | Cerberus Studio |
| [Cartoon Race Track – Oval](https://assetstore.unity.com/packages/3d/environments/roadways/cartoon-race-track-oval-175061) | RCC Design |
| [Lowpoly Sports Car – 2 in 1](https://assetstore.unity.com/packages/3d/vehicles/land/lowpoly-sports-car-2-in-1-52995) | IGIIID |

### Música (OpenGameArt, CC0)

| Faixa | Autor | Uso |
|---|---|---|
| [Pure Raceway](https://opengameart.org/content/pure-raceway) | MintoDog | Corrida |
| [Offline [Pause Menu Music I]](https://opengameart.org/node/75411) | Cleyton Kauffman | Menu e pausa |

### Efeitos sonoros e código

Os sons de motor, batida e semáforo foram gerados de forma procedural, e os scripts em C# foram desenvolvidos com auxílio do Claude (Anthropic).

> Os assets de terceiros pertencem aos seus respectivos autores e seguem as licenças indicadas acima. Eles não estão cobertos pela licença do código deste repositório e não devem ser redistribuídos separadamente.

## Autores

| Nome | Atribuição |
|---|---|
| Gustavo Vitor Ferreira Nunes | Game design, programação em C# |
| Júlio César Nunes | Montagem de cenas, game design |
| Thales Silveira | GDD, UI |

Projeto acadêmico desenvolvido na UNITRI.