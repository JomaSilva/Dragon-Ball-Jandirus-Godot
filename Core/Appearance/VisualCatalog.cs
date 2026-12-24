using System.Text.Json;

namespace Jandirus.Core.Appearance;

/// <summary>Os corpos que uma raca pode usar.</summary>
public sealed class BodyOptions
{
    public List<string> Masculino = [];
    public List<string> Feminino = [];
    /// <summary>Nomes dos tons, quando a raca escolhe TOM em vez de arquivo.</summary>
    public List<string> Tons = [];
    /// <summary>A raca escolhe uma cor livre pro corpo (Majin, Kai).</summary>
    public bool CorLivre;

    public List<string> Para(string genero) =>
        genero == "Female" && Feminino.Count > 0 ? Feminino : Masculino;
}

/// <summary>
/// O catalogo de aparencia que o `Tools/AssetPipeline -- visual` extraiu do DM.
///
/// As DUAS pontas carregam este mesmo arquivo: o cliente pra montar a tela de criacao e
/// desenhar a previa, o servidor pra CONFERIR a ficha que chegou. Sem isso, "escolha so o
/// que existe" seria uma regra do cliente -- e regra que so o cliente conhece nao e regra.
/// </summary>
public sealed class VisualCatalog
{
    public List<(string Nome, string? Sprite)> Cabelos = [];
    public Dictionary<string, BodyOptions> Corpos = new(StringComparer.Ordinal);
    public List<string> Roupas = [];

    /// <summary>
    /// ============================ A ARMADURA E OUTRA LISTA, E DE PROPOSITO ============================
    /// Ela NAO entra no guarda-roupa: a grade da criacao de personagem se monta da <see cref="Roupas"/>,
    /// e no jogo original a armadura tambem nao esta la (o `ClothingChoice()` de ClothesChoose.dm:32+
    /// nao lista nenhuma; armadura e EQUIPAMENTO, com seletor de estilo proprio em Armor.dm:100-123).
    ///
    /// Ela existe aqui por uma razao so, e e a que faz a roupa de NPC funcionar: o <see cref="Sanear"/>
    /// recusa todo caminho fora do catalogo, e e ele que confere a aparencia do NPC antes de ela ir pro
    /// fio. Sem esta lista, vestir um Saiyajin com 'Armor 8' seria descartado EM SILENCIO -- ele nasceria
    /// pelado com codigo jurando que o vestiu. Ver `DmAppearanceScanner.Armaduras`.
    /// ==============================================================================================
    /// </summary>
    public List<string> Armaduras = [];

    /// <summary>
    /// (2026-12-05, o pedido 286) AS FOLHAS DE CORPO QUE SOCAM (`attack`) COM O TRONCO DE FRENTE PRA CAMERA quando viradas pro LADO -- a
    /// lista medida do <see cref="CorposDeFrente"/> (la o porque, e por que ela mora no codigo e nao no `visual.json`). Quem le e o
    /// `CharacterVisual.Escolher`: nestes corpos a roupa sem desenho de soco empresta o parado DE FRENTE. Soco e tiro sao duas listas
    /// porque divergem em 7 folhas (o Frost de forma 1 a 3 soca de lado e atira de frente). Folha fora da lista = o jogo de antes.
    /// </summary>
    public IReadOnlySet<string> SocoDeFrente => CorposDeFrente.NoSoco;

    /// <summary>A irma da <see cref="SocoDeFrente"/> pro tiro (`blast`). Ver la.</summary>
    public IReadOnlySet<string> TiroDeFrente => CorposDeFrente.NoTiro;

    public string? Olhos;

    /// <summary>Corpo padrao pra raca que nao tem entrada propria (o fallback do `Skin()`).</summary>
    public const string CorpoPadraoM = "res://Assets/Sprites/Character Icons/NewPaleMale.tres";
    public const string CorpoPadraoF = "res://Assets/Sprites/Character Icons/NewPaleFemale.tres";

    /// <summary>
    /// (2026-10-18) AS FOLHAS DO BEBE -- `Baby Boy.dmi` e `Baby Girl.dmi` do DU (`Icons/Mobs`). O dono: *"Baby boy se o personagem for
    /// homem e baby girls se for mulher"*. Sao as duas com o vocabulario de um lutador (andar, voar, KO, meditar, treinar, soco e
    /// raio); a `Baby.dmi` tem so o andar.
    /// </summary>
    public const string CorpoDeBebeM = "res://Assets/Sprites/DU/Mobs/Baby Boy.tres";
    public const string CorpoDeBebeF = "res://Assets/Sprites/DU/Mobs/Baby Girl.tres";

    /// <summary>
    /// (2026-10-20) A FOLHA DO NEO TUFFLE NO PROPRIO CORPO -- `Bebi 1 Alt.dmi` (o Baby, cinza, de roupa vermelha e amarela), a que o dono
    /// escolheu. Uma so pros dois generos: o Baby e um. Tem o vocabulario de um lutador (andar, voar, KO, meditar, treinar, soco e raio).
    /// Ver `Appearance.CorpoDoTuffle`.
    /// </summary>
    public const string CorpoDoNeoTuffle = "res://Assets/Sprites/Character Icons/Androids/Bebi 1 Alt.tres";

    /// <summary>
    /// (2026-12-05, o pedido 289) AS CAPAS -- as pecas que balancam AO VENTO da aura de carga (`CharacterVisual.CapaAoVento`). O dono: *"os
    /// jogadores acharam q seria legal manter esse fps alto na capa ao usar power up quando ja tem a aura liberada"* -- "na capa", e so nela.
    /// As onze capas e mantos do guarda-roupa (`roupas` do `visual.json`; nomes do DM no `BancadaDeCriacao`: "Cape", "Small Cloak", "Hooded
    /// Cloak", "XIII Cloak", "Vegeta Cape", "Daimaou Cape", "Flowing Cape", "Piccolo Cape", "Side Cape"...). DE FORA, A PERGUNTAR AO DONO: os
    /// robes de cintura (`BrolyWaistrobe`, `Clothes_WaistRobe`), a `Clothes_CelesRobe` e as asas (`Angel Wings`, `ToSWingsBlack`).
    /// AQUI E NAO NO `visual.json` porque aquele arquivo e reescrito inteiro pelo extrator (`DmAppearanceScanner.Escrever`): uma lista
    /// escrita a mao la sumiria na proxima extracao. Pra mudar quem e capa, mexa so nesta lista.
    /// </summary>
    public static readonly IReadOnlySet<string> Capas = new HashSet<string>(StringComparer.Ordinal)
    {
        "res://Assets/Sprites/Clothes/Clothes_Cape.tres",
        "res://Assets/Sprites/Clothes/ClothesCape2.tres",
        "res://Assets/Sprites/Clothes/Clothes_Cape2.tres",
        "res://Assets/Sprites/Clothes/ClothesDaimaouCape.tres",
        "res://Assets/Sprites/Clothes/Clothes_HoodedCloak.tres",
        "res://Assets/Sprites/Clothes/Clothes_HoodlessCloak.tres",
        "res://Assets/Sprites/Clothes/Clothes_Hooded Cloak 2.tres",
        "res://Assets/Sprites/Clothes/Clothes_KingVegetaCape.tres",
        "res://Assets/Sprites/Clothes/FlowingCape.tres",
        "res://Assets/Sprites/Clothes/ItemPiccoloCape.tres",
        "res://Assets/Sprites/Clothes/Side Cape.tres",
    };

    /// <summary>A folha (o caminho `res://` do `.tres`) e de uma capa? Ver <see cref="Capas"/>.</summary>
    public static bool EhCapa(string folha) => Capas.Contains(folha);

    /// <summary>
    /// Racas que NAO passam pelo passo de cabelo -- as mesmas seis do jogo. Nao e cosmetico:
    /// um Namekuseijin de cabelo espetado seria outra coisa.
    /// </summary>
    private static readonly string[] SemCabelo =
        ["Namekian", "Majin", "Shapeshifter", "Saibaman", "Frost Demon", "BioAndroid"];

    // (O BICHO tambem nao tem cabelo, e nao esta na lista de cima porque nao e raca do jogo: o corpo dele e
    // UMA folha de sprite inteira -- ver `Npc.Animais`.)
    // (E o BILLS e o WHIS pelo mesmo motivo: a folha de cada um ja traz a cabeca desenhada -- ver `Npc.BillsEWhis`.)
    // (E o INTERCEPTADOR das capsulas de companheiro, outra folha so -- ver `Tech.Companheiros`.)
    public static bool TemCabelo(string raca) =>
        Array.IndexOf(SemCabelo, raca) < 0 && !Npc.Animais.EhAnimal(raca) && !Npc.BillsEWhis.EhRacaDivina(raca)
        && !Tech.Companheiros.EhDeFolha(raca);

    /// <summary>
    /// Saiyajin nao escolhe cor de cabelo: o cabelo dele JA e preto no sprite, com os realces
    /// desenhados. No BYOND isso era "forcar preto"; aqui e NAO TINGIR, que da o mesmo
    /// resultado sem apagar o desenho.
    /// </summary>
    public static bool CabeloNatural(string raca) => raca == "Saiyan";

    /// <summary>
    /// (2026-11-02, o pedido 227) OS CORPOS DE CADA RACA PROCEDURAL, montados uma vez a partir do nome dela (`RacaProcedural.Do`): uma
    /// folha so -- a do Kai pintada (`CorLivre`) ou a de um alien com os tons de brilho --, a mesma pra todo o povo.
    /// </summary>
    private readonly Dictionary<string, BodyOptions?> _corposProcedurais = new(StringComparer.Ordinal);

    private BodyOptions? CorposProcedurais(string raca)
    {
        if (Corpos.ContainsKey(raca)) return null;
        // a resposta fica guardada, tambem a do "nao e procedural" (o bicho, o droide): o desenho pergunta por corpo
        if (_corposProcedurais.TryGetValue(raca, out BodyOptions? pronto)) return pronto;
        if (!Races.RacaProcedural.EhProcedural(raca)) { _corposProcedurais[raca] = null; return null; }
        Races.RacaProcedural r = Races.RacaProcedural.Do(raca);
        BodyOptions b;
        if (r.DePeleLivre && Corpos.GetValueOrDefault(Races.RacaProcedural.CorpoDePeleLivre) is { } kai)
            b = new BodyOptions { Masculino = [.. kai.Masculino.Take(1)], Feminino = [.. kai.Feminino.Take(1)], CorLivre = true };
        else
        {
            List<string> aliens = Corpos.GetValueOrDefault(Races.RacaProcedural.CorpoDeAlien)?.Masculino ?? [];
            string? folha = aliens.FirstOrDefault(c => System.IO.Path.GetFileNameWithoutExtension(c) == r.Folha) ?? aliens.FirstOrDefault();
            b = folha == null ? new BodyOptions { Masculino = [CorpoPadraoM], Feminino = [CorpoPadraoF] } : new BodyOptions { Masculino = [folha], Feminino = [folha], Tons = [.. Races.RacaProcedural.Tons] };
        }
        _corposProcedurais[raca] = b;
        return b;
    }

    public BodyOptions CorposDe(string raca) =>
        CorposProcedurais(raca) ??
        (SemOsCorposDasRacasNovasDeTeste && Array.IndexOf(RacasComCorpoDesde20261018, raca) >= 0 ? null : Corpos.GetValueOrDefault(raca))
        ?? new BodyOptions
    {
        Masculino = [CorpoPadraoM],
        Feminino = [CorpoPadraoF],
    };

    /// <summary>
    /// (2026-10-18) AS RACAS QUE GANHARAM CORPO PROPRIO NO CATALOGO -- o dono: *"a raça saibamen n ta com o icone do saibamen, ta com de
    /// humano, (talvez outras raças tb, resolva isso)"*. Ver `DmAppearanceScanner.Corpos`. So o defeito injetado le esta lista.
    /// </summary>
    public static readonly string[] RacasComCorpoDesde20261018 =
        ["Saibaman", "Makyo", "Android", "Alien", "Arlian", "Kanassa", "Gray", "Heran", "Meta", "Yardrat", "SpiritDoll"];

    /// <summary>
    /// (2026-10-18) DEFEITO INJETADO (robo `--diagcorposderaca`): o catalogo volta a nao ter os corpos dessas racas -- o humano palido de
    /// antes. Lido pelo <see cref="CorposDe"/>. Falso em jogo, sempre.
    /// </summary>
    public static bool SemOsCorposDasRacasNovasDeTeste;

    public bool TemCabeloChamado(string nome) => Cabelos.Any(c => c.Nome == nome);

    /// <summary>(2026-12-22, o pedido 481) Quantos cortes, do comeco da lista, entram nos sorteios de habitante. Ver `Cortes480.Acrescentar`.</summary>
    public int CortesDoSorteio { get; internal set; }

    /// <summary>
    /// (2026-12-22, o pedido 481) A folha do corpo da ficha, sem o bebe e sem o Neo Tuffle por cima: os dois sao marcas de um momento, e a cor
    /// que o jogador escolheu e do corpo dele.
    /// </summary>
    public string FolhaDeRepouso481(Appearance ap, string raca, string genero)
    {
        (bool bebe, bool tuffle) = (ap.Bebe, ap.CorpoDoTuffle);
        ap.Bebe = ap.CorpoDoTuffle = false;
        string folha = CorpoSprite(ap, raca, genero);
        (ap.Bebe, ap.CorpoDoTuffle) = (bebe, tuffle);
        return folha;
    }

    /// <summary>(2026-12-22, o pedido 481) Algum corpo desta raca tem familia que o jogador pinta?</summary>
    public bool TemFamilias481(string raca, string genero) => CorposDe(raca).Para(genero).Any(PaletaCorpo481.Pintavel);

    public string? SpriteDoCabelo(string nome) =>
        Cabelos.FirstOrDefault(c => c.Nome == nome).Sprite;

    // =====================================================================
    // O NOME DO .dmi -> O CAMINHO DO .tres
    // =====================================================================
    private Dictionary<string, string>? _porNome;

    /// <summary>
    /// ACHA UMA PECA PELO NOME DO ARQUIVO -- 'Armor 8', 'Clothes_GiTop', 'ClothesNamekJacket'.
    /// Nulo = a arte nao existe neste port.
    ///
    /// ============================ POR QUE PELO NOME, E NAO PELO CAMINHO ============================
    /// Porque a fonte da tabela e o DM, e la a peca e citada por ARQUIVO ('Armor 8.dmi'). Escrever o
    /// `res://Assets/Sprites/Clothes/Armor/Armor 8.tres` na tabela seria transcrever um caminho de
    /// Godot dentro do Core -- que e o que a regra da casa proibe -- e envelheceria calado no dia em
    /// que a pasta mudasse: o caminho errado nao resolve, e o NPC volta a nascer pelado sem que
    /// ninguem saiba por que.
    ///
    /// Pelo nome, mover a pasta nao quebra nada, e o que quebra de verdade (a arte SUMIR) devolve
    /// nulo, que e o unico jeito de a falta ser DENUNCIADA em vez de silenciosa.
    ///
    /// CAIXA ALTA/BAIXA NAO IMPORTA, pela mesma armadilha que o extrator ja documenta: o proprio jogo
    /// escreve o mesmo arquivo de dois jeitos ('HairFemalePonytail' x 'HairFemalePonyTail').
    /// =========================================================================================
    /// </summary>
    public string? Peca(string nomeDoArquivo)
    {
        if (string.IsNullOrEmpty(nomeDoArquivo)) return null;
        _porNome ??= Indexar();
        return _porNome.GetValueOrDefault(Base(nomeDoArquivo));
    }

    private Dictionary<string, string> Indexar()
    {
        var idx = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // ROUPA PRIMEIRO, ARMADURA DEPOIS: se um nome existir nas duas listas vence o guarda-roupa,
        // que e a lista que o jogador tambem ve. Hoje nao ha colisao; a ordem e pra quando houver.
        foreach (string c in Roupas) idx.TryAdd(Base(c), c);
        foreach (string c in Armaduras) idx.TryAdd(Base(c), c);
        return idx;
    }

    // =====================================================================
    // A ARMADURA, VISTA COMO ARMADURA (2026-10-12)
    // =====================================================================
    private HashSet<string>? _armaduras;
    private Dictionary<string, string>? _armaduraPorNome;

    /// <summary>
    /// ESTA FOLHA E DE ARMADURA? -- pelo CAMINHO, e e a pergunta que decide se a peca protege quem a veste
    /// (`Items.ArmaduraDeTech`) e com que prefixo ela e guardada na mochila (`Items.RoupaGuardada`).
    ///
    /// PELO CAMINHO E NAO PELO NOME porque ha folha com o mesmo nome nas duas listas: a 'GinsDynastyArmorRed' e a
    /// 'Uncoloured Armour Plating' existem na raiz de `Clothes` (roupa de guarda-roupa, de graca na criacao) e
    /// dentro de `Armor` (armadura, que se fabrica). Sao a mesma arte e duas coisas diferentes.
    /// </summary>
    public bool EhArmadura(string caminho) =>
        (_armaduras ??= new HashSet<string>(Armaduras, StringComparer.Ordinal)).Contains(caminho);

    /// <summary>
    /// ACHA UMA ARMADURA PELO NOME DO ARQUIVO -- so na lista de armaduras. E a irma da <see cref="Peca"/> pra quem
    /// JA SABE que procura armadura (a peca guardada com o prefixo de armadura, a arte escolhida na tela): la o
    /// guarda-roupa vence o empate de nome, e aqui ele nem entra.
    /// </summary>
    public string? PecaDeArmadura(string nomeDoArquivo)
    {
        if (string.IsNullOrEmpty(nomeDoArquivo)) return null;
        if (_armaduraPorNome == null)
        {
            _armaduraPorNome = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string c in Armaduras) _armaduraPorNome.TryAdd(Base(c), c);
        }
        return _armaduraPorNome.GetValueOrDefault(Base(nomeDoArquivo));
    }

    /// <summary>O nome do arquivo de uma folha, sem pasta e sem extensao -- como a mochila e a tela de escolha o escrevem.</summary>
    public static string NomeDoArquivo(string caminho) => Base(caminho);

    /// <summary>O nome do arquivo, sem pasta e sem extensao. Serve pro 'x.dmi' do DM e pro 'res://.../x.tres'.</summary>
    private static string Base(string caminho)
    {
        int barra = caminho.LastIndexOf('/');
        string nome = barra >= 0 ? caminho[(barra + 1)..] : caminho;
        int ponto = nome.LastIndexOf('.');
        return ponto > 0 ? nome[..ponto] : nome;
    }

    public static VisualCatalog Parse(string json)
    {
        var cat = new VisualCatalog();
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement raiz = doc.RootElement;

        if (raiz.TryGetProperty("cabelos", out JsonElement cab))
            foreach (JsonElement c in cab.EnumerateArray())
            {
                string nome = c.GetProperty("nome").GetString() ?? "";
                JsonElement sp = c.GetProperty("sprite");
                cat.Cabelos.Add((nome, sp.ValueKind == JsonValueKind.Null ? null : sp.GetString()));
            }

        // (2026-12-21, o pedido 480) A mesma lista no servidor, na criacao e no guarda-roupa.
        if (cat.Cabelos.Count > 0) Cortes480.Acrescentar(cat);

        if (raiz.TryGetProperty("corpos", out JsonElement corp))
            foreach (JsonProperty p in corp.EnumerateObject())
            {
                var b = new BodyOptions { CorLivre = p.Value.GetProperty("corLivre").GetBoolean() };
                foreach (JsonElement s in p.Value.GetProperty("masculino").EnumerateArray())
                    b.Masculino.Add(s.GetString() ?? "");
                foreach (JsonElement s in p.Value.GetProperty("feminino").EnumerateArray())
                    b.Feminino.Add(s.GetString() ?? "");
                foreach (JsonElement s in p.Value.GetProperty("tons").EnumerateArray())
                    b.Tons.Add(s.GetString() ?? "");
                cat.Corpos[p.Name] = b;
            }

        if (raiz.TryGetProperty("roupas", out JsonElement rou))
            foreach (JsonElement s in rou.EnumerateArray())
                cat.Roupas.Add(s.GetString() ?? "");

        // AUSENTE E VAZIO, e nao erro: um `visual.json` gerado antes desta secao continua carregando.
        // O que ele produz e NPC sem armadura -- ver `RoupaDeNpc`, que denuncia a peca que nao resolve.
        if (raiz.TryGetProperty("armaduras", out JsonElement arm))
            foreach (JsonElement s in arm.EnumerateArray())
                cat.Armaduras.Add(s.GetString() ?? "");

        if (raiz.TryGetProperty("olhos", out JsonElement olh) && olh.ValueKind != JsonValueKind.Null)
            cat.Olhos = olh.GetString();

        return cat;
    }

    // =====================================================================
    // VALIDACAO -- a mesma dos dois lados
    // =====================================================================
    /// <summary>
    /// Confere a aparencia contra o catalogo e CORRIGE o que der, em vez de recusar tudo.
    /// Devolve o motivo quando algo era invalido (pro servidor registrar), ou vazio.
    ///
    /// A postura e deliberada: aparencia nao da vantagem nenhuma em jogo, entao um indice
    /// fora da faixa nao merece derrubar a conexao -- merece virar o valor padrao. O que NAO
    /// se aceita e sprite fora do catalogo, porque isso e o cliente inventando caminho.
    /// </summary>
    public string Sanear(Appearance ap, string raca, string genero)
    {
        var erros = new List<string>();

        BodyOptions corpos = CorposDe(raca);
        List<string> lista = corpos.Para(genero);

        // ============================ O BIO-ANDROIDE TEM LISTA PROPRIA, E ELA E O DEGRAU ============================
        // `Corpos` dele nao esta no `visual.json` (o extrator nao tem passo pra essa raca -- ver
        // `Races.BioAndroids.Corpos`), entao o `CorposDe` devolveria a lista PADRAO de um item so e
        // este saneamento zeraria o indice: um bio na forma perfeita voltaria a larva TODA VEZ que
        // alguem chamasse `Sanear` -- que e o login, a criacao e cada troca de aparencia.
        //
        // Foi o mesmo modo de falha que o audit apontou no Androide ("um Humano com corpo 2 cai pra
        // 0" ao virar `Race = "Android"`); aqui ele seria pior, porque apagaria PROGRESSAO e nao
        // gosto.
        // =========================================================================================================
        // O BICHO pelo mesmo argumento, com a lista dele: o indice e a ESPECIE (`Npc.Animais.Folhas`), e zera-lo
        // aqui transformaria toda vaca em lobo.
        int quantos = Races.BioAndroids.EhBio(raca) ? Races.BioAndroids.Corpos.Length
                    : Npc.Animais.EhAnimal(raca) ? Npc.Animais.Folhas.Length
                    : lista.Count;
        // (2026-10-16) O CORPO DA SAGA DO MAJIN e estado permanente do corpo e mora numa faixa reservada do mesmo indice
        // (`Races.SagaDoMajin.PrimeiroCorpo`): zera-lo aqui devolveria o Majin da forma 4 ao corpo de criacao em todo
        // saneamento. Quem impede um cliente de NASCER com ele e a criacao (`GameServer`), e nao este saneamento.
        bool daSaga = raca == "Majin" && Races.SagaDoMajin.EhCorpoDaSaga(ap.Corpo);
        bool evoluido = raca == "Demon" && Races.EvolucaoDemonio.EhCorpoEvoluido(ap.Corpo);
        // (2026-12-18, o pedido 430) Guarda as duas escolhas antes e depois da evolucao.
        if (!evoluido && (raca != "Demon" || ap.Corpo != Races.EvolucaoDemonio.CorpoInicial))
            ap.CorJanemba = ap.CorJanemba2 = null;
        ap.SanearCoresBio448(raca);
        ap.SanearCoresFrost466(raca);
        if (!daSaga && !evoluido && (ap.Corpo < 0 || ap.Corpo >= quantos))
        {
            if (ap.Corpo != 0) erros.Add("corpo fora da lista da raca");
            ap.Corpo = 0;
        }

        if (ap.Tom < 0 || ap.Tom >= Math.Max(corpos.Tons.Count, 1))
        {
            if (ap.Tom != 0) erros.Add("tom fora da lista");
            ap.Tom = 0;
        }

        if (!TemCabelo(raca))
        {
            ap.Cabelo = "Bald";
        }
        else if (!TemCabeloChamado(ap.Cabelo))
        {
            erros.Add($"estilo de cabelo desconhecido: {ap.Cabelo}");
            ap.Cabelo = "Bald";
        }

        if (CabeloNatural(raca)) ap.CorCabelo = null;
        // Majin e Kai escolhem a cor do corpo. (2026-12-22, o pedido 481) E toda folha nova de familias abertas (`PaletaCorpo481`). As outras
        // familias ficam na ficha mesmo quando o corpo do momento nao as tem: o Majin que passa pela forma gorda volta com a calca que escolheu.
        if (!CorposDe(raca).CorLivre && !evoluido && PaletaCorpo481.Da(FolhaDeRepouso481(ap, raca, genero))?.Pinta(0) != true) ap.CorPele = null;
        if (!TemFamilias481(raca, genero)) ap.LimparCores481();

        // roupa: so o que esta no catalogo, e no maximo o teto do guarda-roupa
        //
        // A COR VIAJA JUNTO. O filtro e por CAMINHO -- duas pecas iguais com cores diferentes
        // continuam sendo a mesma peca, e vence a primeira --, mas a peca que passa leva a cor
        // que o jogador escolheu. Filtrar so o caminho e remontar sem a cor perderia a tintura
        // toda vez que alguem confirmasse a criacao.
        var limpo = new List<PecaDeRoupa>();
        foreach (PecaDeRoupa peca in ap.Roupa)
        {
            if (limpo.Count >= Appearance.MaxRoupa) { erros.Add("mais roupa que o guarda-roupa aguenta"); break; }
            // ARMADURA VALE TAMBEM. Nao e frouxidao: `Armaduras` e catalogo extraido do disco pelo
            // mesmo passo que a roupa, so que numa lista que a grade da criacao nao oferece. O que
            // esta linha continua recusando e o que sempre recusou -- caminho que nao veio de
            // catalogo nenhum, ou seja o cliente inventando arquivo.
            if (!Roupas.Contains(peca.Caminho) && !Armaduras.Contains(peca.Caminho))
            { erros.Add($"roupa fora do catalogo: {peca.Caminho}"); continue; }
            // (2026-12-20, o pedido 470) Tinta invalida nao remove uma peca legitima.
            if (!limpo.Any(p => p.Caminho == peca.Caminho))
                limpo.Add(peca.Valida470() ? peca : new PecaDeRoupa(peca.Caminho, peca.Cor));
        }
        // ESCREVE NO LUGAR, e nao troca a instancia: a tela de criacao guarda widgets ligados a
        // ESTA lista, e trocar o objeto por baixo deles deixava os botoes da grade afirmando que
        // uma peca esta vestida depois de o `Sanear` te-la tirado.
        ap.Roupa.Clear();
        ap.Roupa.AddRange(limpo);

        return string.Join("; ", erros);
    }

    /// <summary>
    /// O sprite do corpo, ja resolvido -- e o que a previa e o jogo desenham.
    ///
    /// Namekuseijin e caso a parte: o TOM manda no arquivo. Verde claro, verde e verde
    /// escuro sao o MESMO sprite com brilho diferente; albino e outro arquivo.
    /// </summary>
    public string CorpoSprite(Appearance ap, string raca, string genero)
    {
        // (2026-10-18) O RECEM-NASCIDO ANDA NA FOLHA DO BEBE, antes de qualquer regra de raca: o corpo de quem acabou de nascer e o do
        // bebe, e o que ele escolheu na criacao volta quando ele cresce (`Appearance.Bebe`). O resto do boneco some na `Escondida`.
        if (ap.Bebe) return genero == "Female" ? CorpoDeBebeF : CorpoDeBebeM;

        // (2026-10-20) O NEO TUFFLE NO PROPRIO CORPO ANDA NA FOLHA DO BABY, pelo mesmo argumento do bebe: o corpo dele e esse, seja qual for o
        // que ele escolheu na criacao (`Appearance.CorpoDoTuffle`). O cabelo e os olhos de gente somem na `Escondida`; a roupa fica.
        if (ap.CorpoDoTuffle) return CorpoDoNeoTuffle;

        // ============================ O FROST DEMON NAO TEM CORPO NO CATALOGO ============================
        // E de proposito, e nao um buraco: o corpo dele E a forma em que ele esta, e as formas sao
        // escolhidas na criacao (ver `Races.FormasDeFrost`). Sem esta saida ele caia no
        // `CorpoPadrao` la embaixo e o Freeza aparecia como um humano palido -- na previa da
        // criacao, no retrato do slot, e no mundo pra todo mundo.
        //
        // AQUI SEMPRE SAI A FORMA BASE. Trocar de forma em jogo e outro caminho (o combate decide
        // em que degrau o corpo esta e pede o sprite daquele indice); este metodo responde "como
        // este personagem se parece", e a resposta e o corpo em que ele anda.
        // =================================================================================================
        if (Races.FormasDeFrost.EhFrost(raca) && ap.FormasDeFrost.Count > 0)
            return Races.FormasDeFrost.Caminho(ap.FormasDeFrost[0]);

        // ============================ E O BIO-ANDROIDE PELO MESMO ARGUMENTO, COM OUTRO INDICE ============================
        // O corpo dele E o degrau em que ele esta (`DNALabs.dm` troca `icon` **e** `oicon` a cada
        // evolucao), e a lista dos quatro nao esta no catalogo pelo motivo escrito em
        // `Races.BioAndroids.Corpos`. O indice sai de `ap.Corpo` -- o MESMO campo que toda raca usa
        // pra dizer qual corpo e o dela --, e e isso que faz a evolucao viajar pela rede sem canal
        // novo: o servidor escreve o indice, `TrocarAparencias` reapresenta o boneco, e todo mundo
        // na zona ve a criatura mudar.
        //
        // AQUI SAI O CORPO DE REPOUSO, como no ramo do Frost logo acima. A Super Perfeita e forma e
        // sai por `Client.CorposDeForma`.
        // =============================================================================================================
        // (2026-10-19) O CELL JR do torneio do Cell: um corpo RESERVADO do bio (`Npc.TorneioDoCell.CorpoDoCellJr`), fora dos degraus -- a folha
        // dele e a do pedido do dono (`Cell Jr.png`). A criacao saneia o indice pra dentro da lista: so o NPC o tem.
        if (Races.BioAndroids.EhBio(raca) && ap.Corpo == Npc.TorneioDoCell.CorpoDoCellJr) return Npc.TorneioDoCell.FolhaDoCellJr;
        if (Races.BioAndroids.EhBio(raca))
            return Races.BioAndroids.Corpos[
                Math.Clamp(ap.Corpo, 0, Races.BioAndroids.Corpos.Length - 1)];

        // ============================ E O BICHO, QUE E UMA FOLHA SO ============================
        // O corpo de um animal (lobo, vaca, galinha -- `Npc.Animais`) nao e o boneco em camadas: e a folha
        // inteira da especie, e o indice dela viaja em `ap.Corpo` como o degrau do bio logo acima. Sem cabelo,
        // sem roupa e sem olhos por cima (ver `TemCabelo` e `CorpoTemRosto`).
        // =======================================================================================
        if (Npc.Animais.EhAnimal(raca)) return Npc.Animais.CaminhoDaFolha(ap.Corpo);

        // ============================ (2026-10-16) E O CORRUPTED MAJIN NA SAGA, PELO MESMO ARGUMENTO DO BIO ============================
        // O corpo dele E o degrau da saga em que ele esta (`majin_apply_form_icon`, `Magic/MajinSaga.dm:404-408`: o `icon` trocado
        // e nunca devolvido), e o indice mora numa faixa reservada de `ap.Corpo` -- ver `Races.SagaDoMajin.PrimeiroCorpo`. A cor
        // que ele escolheu na criacao continua tingindo por cima (`icon += majin_color`), pelo canal de sempre (`TintaDoCorpo`).
        // ======================================================================================================================
        if (Races.SagaDoMajin.FolhaDoCorpo(ap.Corpo) is { } folhaDaSaga) return folhaDaSaga;
        if (Races.EvolucaoDemonio.FolhaDoCorpo(ap.Corpo) is { } folhaDoDemonio) return folhaDoDemonio;

        // (2026-11-01, o pedido 218) E O KID BOO DA SAGA, pelo mesmo caminho: a folha da Forma Pura num indice reservado -- ver `Npc.SagaDoBuu`.
        if (Npc.SagaDoBuu.FolhaDoCorpo(ap.Corpo) is { } folhaDoKid) return folhaDoKid;

        // (2026-10-19) E O GRANDE PATRIARCA DE NAMEK, pelo mesmo caminho: a folha dele num indice reservado de `ap.Corpo` -- o
        // `M.icon = 'NamekOld - Guru Style.dmi'` da fabrica do DM. Ver `Npc.Patriarca.Corpo`.
        if (Npc.Patriarca.FolhaDoCorpo(ap.Corpo) is { } folhaDoPatriarca) return folhaDoPatriarca;

        // (2026-10-24) E A ANDROIDE 18, pelo mesmo caminho: a folha propria dela (ja vestida, com os olhos) num indice reservado -- ver
        // `Npc.Androides`.
        if (Npc.Androides.FolhaDoCorpo(ap.Corpo) is { } folhaDa18) return folhaDa18;

        // (2026-10-24) E A TROPA DO FREEZA, pelo mesmo caminho: uma das seis folhas que o dono escolheu, sorteada quando o soldado nasce, numa
        // faixa reservada -- ver `Npc.FolhasDaTropa`.
        if (Npc.FolhasDaTropa.FolhaDoCorpo(ap.Corpo) is { } folhaDaTropa) return folhaDaTropa;

        // (2026-11-05, o pedido 230) E O CUI E AS FORCAS GINYU de folha propria (o Cui, o Ginyu, o Burter e o Guldo), pelo mesmo caminho: a folha
        // do personagem num indice reservado -- ver `Npc.CapangasDoFreeza`.
        if (Npc.CapangasDoFreeza.FolhaDoCorpo(ap.Corpo) is { } folhaDoCapanga) return folhaDoCapanga;

        // (2026-11-13, o pedido 232) E O PUI PUI, O DABURA E O BABIDI, pelo mesmo caminho: a folha do personagem num indice reservado -- ver
        // `Npc.CapangasDoBabidi`.
        if (Npc.CapangasDoBabidi.FolhaDoCorpo(ap.Corpo) is { } folhaDoBabidi) return folhaDoBabidi;

        // ============================ E O BILLS E O WHIS, UMA FOLHA POR PERSONAGEM ============================
        // A "raca" de cada um (fora do `races.json`, como a do bicho) E a chave da folha dele. A diferenca pro bicho
        // e so a de cima: a do Bills vem sem roupa, e ele VESTE a peca dele pela camada de roupa de todo corpo.
        // =======================================================================================================
        if (Npc.BillsEWhis.FolhaDoCorpo(raca) is { } folhaDivina) return folhaDivina;

        // (v0.2.1) O INTERCEPTADOR das capsulas de companheiro: uma folha so, como o bicho -- ver `Tech.Companheiros`.
        if (Tech.Companheiros.FolhaDoCorpo(raca) is { } folhaDoCompanheiro) return folhaDoCompanheiro;

        List<string> lista = CorposDe(raca).Para(genero);
        if (lista.Count == 0) return genero == "Female" ? CorpoPadraoF : CorpoPadraoM;

        int i = raca == "Namekian"
            ? (ap.Tom >= 3 ? 1 : 0)                       // 3 = albino, o resto e o corpo verde
            : Math.Clamp(ap.Corpo, 0, lista.Count - 1);

        return lista[Math.Clamp(i, 0, lista.Count - 1)];
    }

    /// <summary>
    /// (2026-11-20, o pedido 239) AS FOLHAS DE CORPO QUE O <see cref="CorpoSprite"/> DEVOLVE POR UM RAMO PROPRIO, na ordem dos ramos dele: o
    /// bebe, o Neo Tuffle, as formas do Frost, o Cell Jr e os degraus do bio-androide, o Majin da saga e o Kid Boo, o Patriarca, a 18, a
    /// tropa do Freeza, os capangas dele e os do Babidi, o Bills, o Whis e o Interceptador. (A de bicho tem a lista dela,
    /// <see cref="Npc.Animais.Folhas"/>, e a do droide do super computador e um corpo do catalogo.)
    ///
    /// QUEM A LE E O CLIENTE: nenhuma delas vem do `visual.json` (a do Dabura e a unica que tambem esta la), e por isso o aquecimento
    /// do lobby, que so trazia o catalogo, nao as trazia -- a folha era lida do disco, pela thread principal, no quadro em que o
    /// primeiro corpo dela aparecia. Medido em 2026-11-20 pela `--diagestouro --avulsos`: 3 a 7,5 ms por folha, e elas chegam juntas (a
    /// tropa que desembarca sao seis: 20 ms num quadro so).
    ///
    /// QUEM ACRESCENTAR UM RAMO AO `CorpoSprite` ACRESCENTA A FOLHA AQUI. A mesma bancada cobra o de indice reservado: ela varre o
    /// `CorpoSprite` pelos indices de corpo e reprova a folha de fora do catalogo que nao desfilou la (o `GameServer.GruposDoDesfile`).
    /// </summary>
    public static IEnumerable<string> FolhasDeRamoProprio()
    {
        yield return CorpoDeBebeM;
        yield return CorpoDeBebeF;
        yield return CorpoDoNeoTuffle;
        foreach (string forma in Races.FormasDeFrost.Catalogo) yield return Races.FormasDeFrost.Caminho(forma);
        yield return Npc.TorneioDoCell.FolhaDoCellJr;
        foreach (string degrau in Races.BioAndroids.Corpos) yield return degrau;
        foreach (string forma in Races.SagaDoMajin.Corpos) yield return forma;
        foreach (string forma in Races.EvolucaoDemonio.Corpos) yield return forma;
        yield return Races.SagaDoMajin.FolhaDaFormaPura;
        yield return Npc.Patriarca.Folha;
        yield return Npc.Androides.FolhaDa18;
        foreach (string folha in Npc.FolhasDaTropa.Folhas) yield return folha;
        foreach (string folha in Npc.CapangasDoFreeza.Folhas) yield return folha;
        foreach (string folha in Npc.CapangasDoBabidi.Folhas) yield return folha;
        if (Npc.BillsEWhis.FolhaDoCorpo(Npc.BillsEWhis.RacaDoBills) is { } bills) yield return bills;
        if (Npc.BillsEWhis.FolhaDoCorpo(Npc.BillsEWhis.RacaDoWhis) is { } whis) yield return whis;
        if (Tech.Companheiros.FolhaDoCorpo(Tech.Companheiros.RacaDoInterceptador) is { } interceptador) yield return interceptador;
    }

    /// <summary>
    /// O CORPO DE REPOUSO DESTA FICHA DESENHA UM ROSTO? -- a irma da
    /// <see cref="Forms.Catalogo.FolhaTemRosto"/>, do outro eixo.
    ///
    /// ============================ SAO DOIS EIXOS, E SO DOIS ============================
    /// Uma folha de corpo chega ao boneco por exatamente dois caminhos neste port: o corpo da RACA
    /// (<see cref="CorpoSprite"/>, indexado por `Appearance.Corpo`) e o corpo da FORMA
    /// (`CorpoDeForma`, resolvido por `Client.CorposDeForma`). Este metodo responde pelo primeiro, o
    /// `Catalogo.FolhaTemRosto` pelo segundo, e quem cruza os dois e o `CharacterVisual.Escondida` --
    /// que ja e o unico dono da visibilidade de camada.
    ///
    /// HOJE SO O BIO-ANDROIDE RESPONDE "NAO", e ele responde pelo mesmo lugar que ja e dono da lista
    /// de corpos dele (<see cref="Races.BioAndroids.Corpos"/>): a larva e uma barata. Uma raca nova
    /// com um corpo que nao seja gente entra aqui por um `else if` ao lado -- e nao por uma lista de
    /// caminhos `res://` escrita a mao, que e o que apodrece na primeira vez que a pasta de arte
    /// muda de nome.
    ///
    /// **NAO OLHA A FORMA VESTIDA**, de proposito: quem esta em cima manda. Um bio na Super Perfeita
    /// veste a `Bio Android 4`, que tem rosto, e e ela que decide -- mesmo que o corpo por baixo nao
    /// tivesse. (Nao acontece: larva nao alcanca forma nenhuma. Mas a regra nao depende disso.)
    /// ==================================================================================
    /// </summary>
    public static bool CorpoTemRosto(Appearance ap, string raca) =>
        // O BICHO e o segundo que responde "nao": a folha dele ja traz a cara desenhada, e os olhos de gente
        // ficariam flutuando em cima do lobo -- o mesmo defeito da larva.
        // (o BILLS e o WHIS sao o terceiro e o quarto, pela mesma razao do bicho -- ver `Npc.BillsEWhis`.)
        // (2026-10-19) E O SAIBAMAN, pela mesma razao -- ver `OlhosNaFolhaDaRaca`.
        !Npc.Animais.EhAnimal(raca) && !Npc.BillsEWhis.EhRacaDivina(raca) && !Tech.Companheiros.EhDeFolha(raca)
        && !OlhosNaFolhaDaRaca(raca)
        // (2026-10-24) E A FOLHA DA ANDROIDE 18, que ja traz os olhos ciano dela -- o mesmo defeito do Saibaman, numa folha so (`Npc.Androides`).
        && Npc.Androides.FolhaDoCorpo(ap.Corpo) == null
        // (2026-11-13, o pedido 232) E AS FOLHAS DO PUI PUI, DO DABURA E DO BABIDI, que ja trazem o rosto: os olhos de gente cairiam em cima dos
        // olhos amarelos do Pui Pui e acima dos verdes do Dabura -- ver `Npc.CapangasDoBabidi`.
        && !Npc.CapangasDoBabidi.EhCorpoReservado(ap.Corpo)
        && !Races.EvolucaoDemonio.EhCorpoEvoluido(ap.Corpo)
        && (!Races.BioAndroids.EhBio(raca) || Races.BioAndroids.CorpoTemRosto(ap.Corpo));

    /// <summary>
    /// (2026-10-19) A RACA CUJA FOLHA DE CORPO JA TRAZ OS OLHOS DESENHADOS: o Saibaman (`Saibaman - Form 1`, a folha de NPC que virou o corpo
    /// dele em 2026-10-18), com os olhos vermelhos na arte. A camada de olhos de gente caia por cima, dois pontos pretos na testa acima dos
    /// olhos dele -- o dono: *"o overlay de olho no saibaman pode tirar, pq ele fica bugado"*. Por RACA e nao por folha porque a raca so tem
    /// essa folha (`visual.json`, a mesma nos dois generos). Tambem tira o "Colorir os olhos" da criacao dele: nao ha camada pra tingir.
    /// </summary>
    public static bool OlhosNaFolhaDaRaca(string raca) => raca == "Saibaman" && !SaibamanComOlhosDeGenteDeTeste;

    /// <summary>
    /// (2026-10-19) DEFEITO INJETADO (robo `--diagcorposderaca`): o Saibaman volta a vestir os olhos de gente por cima dos dele -- o jogo de
    /// antes. Lido pela <see cref="OlhosNaFolhaDaRaca"/>. Falso em jogo, sempre.
    /// </summary>
    public static bool SaibamanComOlhosDeGenteDeTeste;

    /// <summary>
    /// (2026-11-05, o pedido 230h) A PELE CRAVADA DE UM NPC NUMA RACA SEM COR LIVRE -- o Jeice, de corpo de humano e pele VERMELHA (o dono:
    /// *"usa o body de um humano mas com pele vermelha"*). O jogador dessas racas nunca tem `CorPele` (o <see cref="Sanear"/> a zera); o NPC so
    /// a tem quando o molde crava a `corDaPele`, escrita DEPOIS do saneamento (`GameServer.AparenciaDeNpc`). A tela a pinta em MATIZ, como a
    /// forma que pinta o corpo inteiro (o Orange): a sombra da folha fica, e a cor e a dela. Nula = a pele da folha (ou a cor livre, que e da
    /// <see cref="TintaDoCorpo"/>).
    /// </summary>
    public Rgb? PeleEmMatiz(Appearance ap, string raca) => CorposDe(raca).CorLivre ? null : ap.CorPele;

    /// <summary>
    /// Como tingir o corpo. Duas coisas diferentes:
    ///
    ///   Soma   -- a cor livre de Majin/Kai, SOMADA como o `ICON_ADD` do jogo. Nulo = sem cor.
    ///   Brilho -- multiplicador acima/abaixo de 1, que e como o Namekuseijin faz os tons de
    ///             verde (o jogo soma/subtrai um cinza do MESMO sprite). Sem isso os quatro
    ///             tons de Namekuseijin sairiam todos iguais.
    /// </summary>
    public (Rgb? Soma, float Brilho) TintaDoCorpo(Appearance ap, string raca)
    {
        BodyOptions b = CorposDe(raca);
        if (b.CorLivre) return (ap.CorPele, 1f);
        // (2026-11-02, o pedido 227) a raca procedural de folha de alien: o tom e brilho, como o verde do Namekuseijin
        if (Races.RacaProcedural.EhProcedural(raca)) return (null, Races.RacaProcedural.BrilhoDoTom(ap.Tom));
        if (raca != "Namekian") return (null, 1f);
        // (2026-10-19) A FOLHA DO GRANDE PATRIARCA SAI COMO FOI DESENHADA: os tons clareiam e escurecem o corpo do povo, e a folha dele
        // ja tem a cor dela (`Npc.Patriarca`). O tom sorteado na aparencia do NPC continua na ficha, sem efeito.
        if (Npc.Patriarca.FolhaDoCorpo(ap.Corpo) != null) return (null, 1f);
        return ap.Tom switch
        {
            0 => (null, 1.18f),   // verde claro
            2 => (null, 0.82f),   // verde escuro
            _ => (null, 1f),      // verde normal e albino: o proprio arquivo
        };
    }
}
