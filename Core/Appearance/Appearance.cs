using System.Text.Json.Serialization;

namespace Jandirus.Core.Appearance;

/// <summary>
/// Uma cor de 8 bits por canal. Viaja em 3 bytes na rede.
///
/// ============================ O `JsonConstructor` NAO E ENFEITE ============================
/// Os tres campos sao `readonly`, e o `System.Text.Json` GRAVA campo readonly mas nao LE: sem o
/// atributo, a cor ia pro disco certinha e voltava PRETA. Como a tinta e somada, preto = soma
/// zero = o sprite cru -- entao o efeito era a cor escolhida sumir no primeiro relogin, calada.
///
/// Medido num round-trip real: gravou `{"R":200,"G":10,"B":30}` e leu `#000000`. Com o atributo,
/// leu `#C80A1E`. Valia pra cabelo, olho e corpo desde sempre; a cor de roupa so tornou o defeito
/// grande o bastante pra ser achado.
/// ===========================================================================================
/// </summary>
[method: JsonConstructor]
public readonly struct Rgb(byte r, byte g, byte b)
{
    public readonly byte R = r, G = g, B = b;

    public static readonly Rgb Preto = new(0, 0, 0);
    public static readonly Rgb Branco = new(255, 255, 255);

    public bool Neutra => R == 0 && G == 0 && B == 0;

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";
}

/// <summary>
/// A APARENCIA de um personagem: tudo que se ve, e nada que se calcula.
///
/// Sao poucos campos porque no BYOND tambem eram: o corpo e um ARQUIVO escolhido entre os
/// permitidos da raca, o cabelo e um NOME de estilo, o olho e um unico sprite, e a roupa e
/// uma pilha de ate quatro pecas. Tudo o mais (cabelo de Super Saiyajin, aura, cor de
/// transformacao) e DERIVADO em jogo -- nao e escolha de criacao e nao entra aqui.
///
/// COR E OPCIONAL, E ISSO IMPORTA. Os sprites JA VEM COLORIDOS: o cabelo preto tem os
/// realces desenhados, o olho tem o brilho. Quando ha cor escolhida, ela e SOMADA por cima
/// (o `ICON_ADD` do BYOND), que clareia sem apagar o desenho. Multiplicar -- o reflexo
/// natural em Godot -- destroi: preto vezes qualquer coisa e preto, e o cabelo vira uma
/// mancha sem detalhe. Por isso cada cor aqui e ANULAVEL: nulo = a cor natural do sprite.
///
/// COMO SE DESENHA: uma pilha de camadas, todas com a MESMA animacao, direcao e QUADRO. E o
/// que o BYOND fazia com `vis_contents` + `VIS_INHERIT_DIR|VIS_INHERIT_ICON_STATE`.
///
///     corpo (2)  ->  roupa (3)  ->  cabelo (4)  ->  chapeu (5)  ->  aura (7)
/// </summary>
public sealed class Appearance
{
    /// <summary>Indice do corpo dentro da lista permitida pra raca+genero.</summary>
    public int Corpo;

    /// <summary>
    /// Tom, quando a raca escolhe por TOM e nao por arquivo (Namekuseijin). Indice na lista
    /// de tons do catalogo.
    /// </summary>
    public int Tom;

    /// <summary>Cor livre do corpo (Majin, Kai). Nulo = o proprio sprite.</summary>
    public Rgb? CorPele;

    // (2026-12-18, o pedido 430) Tintas da forma final, guardadas desde a criacao. Nulo usa a cor original daquela regiao.
    public Rgb? CorJanemba, CorJanemba2;

    // (2026-12-18, o pedido 448) Uma paleta por folha: larva, imperfeito, semi, perfeito, Golden Perfect e MAX.
    // Reservar oito posicoes por folha conserva o indice no save. Ausencia de cor e diferente de preto.
    public const int FormasBio448 = 6;
    private const int EspacoBio448 = FormasBio448 * 8;
    public static int CanaisBio448(int forma) => forma switch { 0 => 2, 1 => 7, 2 => 6, 3 or 4 or 5 => 8, _ => 0 };

    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    private Rgb?[]? TintasBio448 { get; set; }

    public bool TemTintasBio448() => TintasBio448 is { Length: EspacoBio448 };

    public Rgb? CorBio448(int forma, int canal) =>
        (uint)canal < CanaisBio448(forma) && TintasBio448 is { Length: EspacoBio448 } cores ? cores[forma * 8 + canal] : null;

    public void PintarBio448(int forma, int canal, Rgb? cor)
    {
        if ((uint)canal >= CanaisBio448(forma)) return;
        if (!TemTintasBio448())
        {
            if (cor == null) return;
            TintasBio448 = new Rgb?[EspacoBio448];
        }
        TintasBio448![forma * 8 + canal] = cor;
        if (cor == null && !Array.Exists(TintasBio448!, c => c.HasValue)) TintasBio448 = null;
    }

    public void LimparBio448(int forma = -1)
    {
        if (forma == -1) TintasBio448 = null;
        else if (CanaisBio448(forma) != 0 && TintasBio448 is { Length: EspacoBio448 } cores)
        {
            Array.Clear(cores, forma * 8, 8);
            if (!Array.Exists(cores, c => c.HasValue)) TintasBio448 = null;
        }
    }

    public void CopiarCoresBio448(Appearance original) =>
        TintasBio448 = original.TintasBio448 is { Length: EspacoBio448 } cores ? [.. cores] : null;

    // (2026-12-18, o pedido 448) Antes de aceitar o visual no cadastro ou no login. Campos antigos continuam ausentes.
    public void SanearCoresBio448(string raca)
    {
        if (!Races.BioAndroids.EhBio(raca) || TintasBio448 is not { Length: EspacoBio448 } cores)
        {
            LimparBio448();
            return;
        }
        for (int forma = 0; forma < FormasBio448; forma++)
        {
            int n = CanaisBio448(forma);
            Array.Clear(cores, forma * 8 + n, 8 - n);
        }
        if (!Array.Exists(cores, c => c.HasValue)) TintasBio448 = null;
    }


    // (2026-12-22, o pedido 481) As familias dos corpos novos. A casa 0 e a pele, que continua no campo de sempre (`CorPele`). As outras tem o
    // mesmo sentido em todo corpo (`PaletaCorpo481`), e a escolha atravessa a troca de forma. Nulo = a cor original, e o save antigo nao muda.
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    private Rgb?[]? TintasCorpo481 { get; set; }

    public bool TemCores481() => TintasCorpo481 is { Length: PaletaCorpo481.Casas };

    public Rgb? CorDoCorpo481(int casa) =>
        casa == 0 ? CorPele : (uint)casa < PaletaCorpo481.Casas && TintasCorpo481 is { Length: PaletaCorpo481.Casas } cores ? cores[casa] : null;

    public void PintarCorpo481(int casa, Rgb? cor)
    {
        if (casa == 0) { CorPele = cor; return; }
        if ((uint)casa >= PaletaCorpo481.Casas) return;
        if (!TemCores481())
        {
            if (cor == null) return;
            TintasCorpo481 = new Rgb?[PaletaCorpo481.Casas];
        }
        TintasCorpo481![casa] = cor;
        if (cor == null && !Array.Exists(TintasCorpo481, c => c.HasValue)) TintasCorpo481 = null;
    }

    public void LimparCores481() => TintasCorpo481 = null;

    public void CopiarCores481(Appearance original) =>
        TintasCorpo481 = original.TintasCorpo481 is { Length: PaletaCorpo481.Casas } cores ? [.. cores] : null;

    /// <summary>Nome do estilo, como no catalogo. "Bald" = careca.</summary>
    public string Cabelo = "Bald";

    /// <summary>Nulo = a cor natural do sprite. E o padrao, e o que o Saiyajin usa sempre.</summary>
    public Rgb? CorCabelo;

    /// <summary>Nulo = o olho como foi desenhado.</summary>
    public Rgb? CorOlho;

    /// <summary>
    /// Ate 4 pecas, como o guarda-roupa do jogo -- cada uma com uma cor OPCIONAL.
    ///
    /// A cor por peca e o pedido do dono ("cada roupa q vc selecionar pode ter a cor alterada").
    /// Nulo = a peca como o artista desenhou, que continua sendo o padrao.
    /// </summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(PecaDeRoupaConverter))]
    public List<PecaDeRoupa> Roupa = [];

    public const int MaxRoupa = 4;

    /// <summary>
    /// OS CORPOS DAS FORMAS DO FROST DEMON, um por degrau, na ordem que
    /// <see cref="Races.FormasDeFrost.DegrausDe"/> devolve. Vazio pra todas as outras racas.
    ///
    /// ============================ POR QUE ISTO E APARENCIA ============================
    /// Um Frost Demon nao tem "um corpo": ele tem tres (ou sete, se for mutante), e trocar de forma
    /// TROCA O SPRITE inteiro. Nao ha um passo de "escolha seu corpo" pra ele no original -- o passo
    /// de aparencia DELE e escolher quais corpos serao as formas, e foi o que o dono confirmou:
    /// "a aparencia do frost demon e onde ele escolhe as formas dele".
    ///
    /// Guardar aqui, e nao no estado de combate, e o que faz a escolha SOBREVIVER: ela e feita uma
    /// vez na criacao, viaja no mesmo pacote do cabelo e da roupa, e e salva com o personagem. O
    /// que o combate guarda e so em QUAL dos degraus o corpo esta agora.
    /// ==================================================================================
    /// </summary>
    public List<string> FormasDeFrost = [];

    // (2026-12-20, o pedido 466) Oito canais por posicao da lista, inclusive quando o mesmo desenho aparece duas vezes.
    // (2026-12-20, o pedido 466) Nulo deixa o pixel natural. Um save sem pintura continua sem este campo.
    private const int LarguraFrost466 = 8;
    private const int EspacoFrost466 = Races.FormasDeFrost.Total * LarguraFrost466;

    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    private Rgb?[]? TintasFrost466 { get; set; }

    public bool TemTintasFrost466() => TintasFrost466 is { Length: EspacoFrost466 };

    private int CanaisFrost466(int slot) =>
        (uint)slot < Races.FormasDeFrost.Total && slot < FormasDeFrost.Count && FormasDeFrost[slot] is { Length: > 0 } nome
            ? Races.PaletaFrost466.Canais(nome) : 0;

    public Rgb? CorFrost466(int slot, int canal) =>
        TintasFrost466 is { Length: EspacoFrost466 } cores && (uint)canal < CanaisFrost466(slot)
            ? cores[slot * LarguraFrost466 + canal] : null;

    public void PintarFrost466(int slot, int canal, Rgb? cor)
    {
        if ((uint)canal >= CanaisFrost466(slot)) return;
        if (!TemTintasFrost466())
        {
            if (cor == null) return;
            TintasFrost466 = new Rgb?[EspacoFrost466];
        }
        TintasFrost466![slot * LarguraFrost466 + canal] = cor;
        if (cor == null && !Array.Exists(TintasFrost466!, c => c.HasValue)) TintasFrost466 = null;
    }

    public void LimparFrost466(int slot = -1)
    {
        if (slot == -1) TintasFrost466 = null;
        else if ((uint)slot < Races.FormasDeFrost.Total && TintasFrost466 is { Length: EspacoFrost466 } cores)
        {
            Array.Clear(cores, slot * LarguraFrost466, LarguraFrost466);
            if (!Array.Exists(cores, c => c.HasValue)) TintasFrost466 = null;
        }
    }

    public void CopiarCoresFrost466(Appearance original) =>
        TintasFrost466 = original.TintasFrost466 is { Length: EspacoFrost466 } cores ? [.. cores] : null;

    public void SanearCoresFrost466(string raca)
    {
        if (!Races.FormasDeFrost.EhFrost(raca) || FormasDeFrost.Count is not (3 or 7)
            || TintasFrost466 is not { Length: EspacoFrost466 } cores)
        {
            LimparFrost466();
            return;
        }
        for (int slot = 0; slot < Races.FormasDeFrost.Total; slot++)
        {
            int n = CanaisFrost466(slot);
            Array.Clear(cores, slot * LarguraFrost466 + n, LarguraFrost466 - n);
        }
        if (!Array.Exists(cores, c => c.HasValue)) TintasFrost466 = null;
    }

    // (2026-12-20, o pedido 466) A classe de um filho pode mudar a quantidade de posicoes. A base continua no degrau 5.
    // (2026-12-20, o pedido 466) Trocar de desenho limpa apenas as regioes desse degrau.
    public void TrocarFormasFrost466(List<string> novas)
    {
        var anteriores = FormasDeFrost;
        var tintas = TintasFrost466;
        FormasDeFrost = novas;
        LimparFrost466();
        if (tintas is not { Length: EspacoFrost466 }) return;
        for (int d = 1; d <= Races.FormasDeFrost.Total; d++)
        {
            int antes = Races.FormasDeFrost.SlotDoDegrau(d, anteriores.Count);
            int agora = Races.FormasDeFrost.SlotDoDegrau(d, novas.Count);
            if (antes < 0 || agora < 0 || anteriores[antes] != novas[agora]) continue;
            int n = CanaisFrost466(agora);
            for (int canal = 0; canal < n; canal++)
                if (tintas[antes * LarguraFrost466 + canal] is { } cor) PintarFrost466(agora, canal, cor);
        }
    }

    /// <summary>
    /// ============================ A COR DA CHAMA DESTE PERSONAGEM ============================
    /// A aura da BASE (e a do Mistico, ver `Catalogo.ChamaDoJogador`) e pessoal: no original ela e
    /// sorteada no nascimento -- `AuraR/G/B = rand(0,255)` (`CharacterCreation.dm:25-27`), somada
    /// (`ICON_ADD`) sobre a `colorablebigaura` em `:32-40`.
    ///
    /// NULO NAO E "sem cor", E "derive": quem le passa pelo funil <see cref="CorDeAura.DaFicha"/>.
    /// (2026-12-11, o pedido 363) A AURA SEGUE O KI -- o dono: *"sincronize a cor da aura com a cor padrao dos ataques de ki do
    /// personagem"*, e escolheu *"Aura segue o ki"*. Nulo, a aura e a do <see cref="CorKi"/> levada pra faixa da folha do DM
    /// (<see cref="CorDeAura.DoKi"/>), e a chama acesa (a conta mais viva do pedido 233) sai no tom do ki. NO JOGADOR O CAMPO FICA
    /// NULO: o `AccountStore.ParaJogador` o anula em todo login, e o sorteio que todo save de antes tem aqui (o
    /// <see cref="CorDeAura.De"/>, de nome + instante de criacao, gravado no primeiro `Persistir`) sai sem ramo de migracao.
    ///
    /// PREENCHIDO E O OVERRIDE, e ganha do ki: o NPC e o bicho, que sorteiam a deles pelo LUGAR onde nasceram
    /// (<see cref="CorDeAura.DeSemente"/>), e os palcos das bancadas. E a mesma semantica de
    /// <see cref="CorCabelo"/> / <see cref="CorOlho"/>: nulo = o padrao, preenchido = a escolha.
    ///
    /// ANULAVEL TAMBEM POR SEGURANCA DE SAVE, e isso foi MEDIDO nas duas direcoes (save velho no
    /// binario novo le nulo; save novo no binario velho ignora a propriedade desconhecida). O que
    /// derruba uma conta neste projeto nao e campo novo: e mudar o TIPO de algo que ja esta no
    /// disco -- ver o cabecalho do <see cref="PecaDeRoupaConverter"/>.
    /// =====================================================================================
    /// </summary>
    public Rgb? CorAura;

    /// <summary>
    /// ============================ A COR DOS ATAQUES DE KI DESTE PERSONAGEM ============================
    /// **Nao e a mesma coisa que <see cref="CorAura"/>, e o original sorteia as DUAS, uma embaixo da
    /// outra** (`CharacterCreation.dm:25-30`):
    ///
    ///     AuraR/G/B  = rand(0,255)      -- a chama que sai do corpo
    ///     blastR/G/B = rand(0,255)      -- o que sai da MAO
    ///
    /// Este port tinha colapsado as duas numa so, e a decisao estava escrita e defendida em
    /// `ReceitaDeProjetil.Nome`: *"cada personagem ja tem a cor do proprio ki (`Appearance.CorAura`)
    /// (...) mandar a cor junto do tiro criaria a segunda resposta"*. Enquanto o tiro era um circulo
    /// PINTADO com aquela cor, o atalho nao aparecia.
    ///
    /// ============================ E ELE APARECEU NO PRIMEIRO PIXEL DE ARTE DE VERDADE ============================
    /// A folha de ki e cinza e o BYOND SOMA a cor por cima (`A.icon += rgb(blastR,blastG,blastB)`,
    /// `beams.dm:132`). Somar so mostra cor onde a folha e ESCURA -- e a `CorAura` deste port nao e
    /// o `rand(0,255)` do DM: ela e <c>min(255, 200 + rand(0,255))</c>, media ~247 (ver
    /// <see cref="CorDeAura"/>, que explica por que o 200 e obrigatorio la -- o shader da aura
    /// MULTIPLICA e precisa do valor ja somado).
    ///
    /// Medido nas folhas: `Beam3.dmi` tem tom dominante 192 e `BeamMasenko.dmi` 247. Com a cor da
    /// aura (~247) **todo canal de todo tiro satura em 255**: o jogo inteiro atirando branco. Com o
    /// sorteio cru do DM, ~25% dos canais ficam abaixo do teto num `Beam3` e a cor aparece -- que e
    /// a variedade que o original tem.
    ///
    /// Ou seja: nao sao duas respostas pra a mesma pergunta, sao duas perguntas. A chama e a
    /// aparencia do CORPO e passa por um shader que multiplica; o tiro e a aparencia do que sai da
    /// MAO e passa por uma soma. O atalho de usar uma pela outra so era invisivel enquanto nao
    /// havia arte.
    /// ========================================================================================================
    ///
    /// NULO = DERIVAR, exatamente como a <see cref="CorAura"/>: <see cref="CorDoTiro.De"/> e funcao
    /// pura de nome + instante de criacao, que todo save ja tem. Sem ramo de migracao, sem campo
    /// obrigatorio, e estavel entre logins. O campo existe pelo mesmo motivo do outro -- ser o
    /// OVERRIDE do dia em que houver uma tela pra escolher.
    ///
    /// (2026-12-11, o pedido 363) E A AURA DO JOGADOR SAI DAQUI: o funil <see cref="CorDeAura.DaFicha"/> leva esta cor pra faixa da
    /// folha do DM (<see cref="CorDeAura.DoKi"/>). Trocar o ki (o `ca_cor`, a mesa de tecnicas) troca a aura junto.
    /// </summary>
    public Rgb? CorKi;

    /// <summary>
    /// ============================ O POTENCIAL DESPERTO APARECE NA PELE DESTE CORPO? ============================
    /// Dono, 2026-10-13: *"nameks q tem potential unlocked/mistico ficam levemente amarelados a cor de pele"*. Quem
    /// decide e o servidor (`Forms.Catalogo.PotencialMarcaAPele`), e a resposta chega ao cliente no `S2C.PeerLook`,
    /// num byte AO LADO da aparencia.
    ///
    /// **NAO VAI PRO DISCO E NAO VIAJA NO `PutAppearance`**, e as duas ausencias sao a regra: e um fato do corpo
    /// DERIVADO da ficha de luta, e gravado num save ele sobreviveria ao que o produziu (o argumento que deixou o
    /// tipo de fusao fora deste objeto); e o `PutAppearance` e tambem o que o CLIENTE manda no `JoinRequest` -- um
    /// campo destes ali seria o jogador dizendo ao servidor de que cor e a propria pele.
    ///
    /// MORA AQUI MESMO ASSIM, do lado de quem LE: o boneco pinta o corpo a partir da ficha visual
    /// (`CharacterVisual.Vestir`), e um fato que muda a pele e parte do que ele precisa pra pintar. Um mapa
    /// `id -> tem potencial` ao lado do `World._looks` seria um segundo registro pra envelhecer sozinho.
    /// ===========================================================================================================
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool PotencialNaPele;

    /// <summary>
    /// O SCOUTER LIGADO APARECE NO ROSTO, E OS PESOS VESTIDOS NO CORPO (dono, 2026-10-13) -- irmaos do
    /// <see cref="PotencialNaPele"/>, e pelos mesmos dois motivos fora do disco e fora do `PutAppearance`: sao fatos
    /// do corpo que o SERVIDOR deriva (`Items.EquipamentoNoCorpo`), e chegam no `S2C.PeerLook` ao lado da aparencia.
    /// `PesosNoCorpo` e o caminho da folha que os pesos usam; vazio = sem pesos no corpo.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ScouterNoRosto;

    [System.Text.Json.Serialization.JsonIgnore]
    public string PesosNoCorpo = "";

    /// <summary>(v0.2.1) As luvas e as botas de dreno vestidas -- irmas do scouter e dos pesos: ver `Items.EquipamentoNoCorpo`.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool LuvasDeDreno, BotasDeDreno;

    /// <summary>(v0.2.1) Este corpo esta velejando: o barco aparece embaixo dele. Ver `Jandirus.Core.Tech.Barco`.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool NoBarco;

    /// <summary>(v0.2.1) O capacete do "Henshin!" do relogio de teleporte. Ver `Jandirus.Core.Tech.Teleporte`.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CapaceteDoRelogio;

    /// <summary>
    /// (2026-10-15) A FORMA GIGANTE: o corpo inteiro dobra de tamanho (`CharacterVisual.PorteDoGigante`). Irma do capacete:
    /// fato do corpo que o servidor deriva (o buff `Giant_Form`) e manda nas marcas do `S2C.PeerLook`.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Gigante;

    /// <summary>
    /// (v0.3.0) ESTE CORPO NAO SANGRA -- o Majin, e o bio com sangue Majin (`Feridas.NaoSangra` da raca com sangue, que so o
    /// servidor sabe montar de um corpo alheio). Vai no bit 7 das marcas do `S2C.PeerLook`, e e o que o jato de sangue do
    /// golpe pergunta (`World.NaoSangraNaTela`).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool SemSangue;

    /// <summary>
    /// (2026-11-05, o pedido 230i) O CORPO 20% MAIOR (o Recoome): fato do molde que o servidor manda no bit 3 do segundo byte de marcas do
    /// `S2C.PeerLook`, e a tela desenha pelo `CharacterVisual.PorteDoCorpulento`. Ver `Npc.MoldeDeNpc.Corpulento`.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Corpulento;

    /// <summary>
    /// (2026-10-18) ESTE CORPO ACABOU DE NASCER: o filho Humano, Saiyajin ou meio-Saiyajin de dois jogadores anda como BEBE na
    /// primeira hora de jogo (`Races.Filhos.NasceBebe`). O dono: *"na forma de bebe eles so vao ser o sprite sem overlay"* -- o corpo
    /// vira a folha do bebe (`VisualCatalog.CorpoSprite`) e o boneco nao veste nada por cima (`CharacterVisual.Escondida`).
    ///
    /// Fora do disco pelo motivo dos irmaos de cima: quem conta o tempo e o SERVIDOR (`ServerPlayer.BebeRestanteS`, que vai no save
    /// do personagem), e o fato chega no segundo byte de marcas do `S2C.PeerLook`.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Bebe;

    // (2026-12-21, o pedido 480) A previa do corpo jovem e as bancadas o pedem explicitamente.
    // Nao e uma escolha de idade do personagem e nao vai para o save.
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Jovem480;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Freeza480;

    /// <summary>
    /// (2026-10-18) ESTE CORPO ESTA POSSUIDO PELO NEO TUFFLE: o cabelo fica branco-acinzentado (<see cref="CinzaDoTuffle"/>), de toda
    /// raca -- o Saiyajin tambem, que nao aceita a cor escolhida na criacao. Irmao do <see cref="Bebe"/>: o bit 1 do segundo byte de marcas
    /// do `S2C.PeerLook`, e o servidor e quem sabe (`GameServer.NeoTuffle.cs`).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CabeloDoTuffle;

    /// <summary>O branco-acinzentado do cabelo possuido -- SOMADO ao molde quase preto do cabelo, como toda cor de cabelo.</summary>
    public static readonly Rgb CinzaDoTuffle = new(196, 196, 204);

    /// <summary>
    /// (2026-12-02, o pedido 281) ESTE CORPO PASSOU DO AUGE DA RACA: o dono -- *"quando personagem ... sai do apice de idade dele ... o
    /// cabelo dele fica branco"*. De uma vez (<see cref="CinzaDaVelhice"/>), de toda raca, o Saiyajin tambem, vivo ou morto. Irmao
    /// do <see cref="CabeloDoTuffle"/>: o bit 4 do segundo byte de marcas do `S2C.PeerLook`, e quem sabe e o servidor (a idade dos outros
    /// nao vem ao cliente). A cor escolhida na criacao continua no disco, intocada: a juventude a devolve sozinha.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CabeloDeVelho;

    /// <summary>
    /// (2026-12-02, o pedido 281) A cor do cabelo de quem passou do auge -- somada ao molde, como a do Tuffle.
    /// (2026-12-06, o pedido 304) CINZA, E NAO MAIS O BRANCO (236, 236, 240): o dono -- *"cabelo de velhice menos branco e mais cinza igual
    /// na vida real"*. Um cinza neutro medio-claro, o do fio grisalho, e e o da TELA: o cliente desconta da tinta a arte do penteado
    /// (`CharacterVisual.GrisalhoNaArte`; no penteado de arte preta, a maioria, a tinta e o proprio cinza).
    /// Mais escuro que o cinza do Tuffle (196, 196, 204, azulado): a posse e a velhice continuam se distinguindo.
    /// </summary>
    public static readonly Rgb CinzaDaVelhice = new(165, 165, 165);

    /// <summary>
    /// (2026-10-20) ESTE CORPO E O DE UM NEO TUFFLE, NO PROPRIO CORPO: o dono -- *"faca com q os neotuffle tenham esse sprite (`Bebi 1
    /// Alt.png`) ao inves de usar o sprite normal do personagem q se transformou em neotuffle"*. O corpo vira a folha do Baby
    /// (`VisualCatalog.CorpoSprite`), que ja traz cabeca e rosto: careca (*"ele n tem cabelo, ele fica careca"*) e sem os olhos de gente
    /// (`CharacterVisual.Escondida`). A roupa da criacao CONTINUA por cima -- escolha do dono, ao contrario do <see cref="Bebe"/>. Dentro de
    /// outro corpo (a posse) o mundo ve o hospede, e este bit nao vai.
    ///
    /// Irmao do <see cref="CabeloDoTuffle"/>: o bit 2 do segundo byte de marcas do `S2C.PeerLook`, e quem sabe e o servidor
    /// (`Fighter.NeoTuffle`, `GameServer.NeoTuffle.cs`). A aparencia escolhida na criacao continua no disco, intocada.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CorpoDoTuffle;

    /// <summary>
    /// (2026-12-23, o pedido 482) O TAMANHO ESCOLHIDO NA CRIACAO (os bits 2 e 3 do byte da fusao no `S2C.PeerLook`). So aparece no corpo de adulto;
    /// o de crianca e a forma inchada tem o seu. Ver `Races.Tamanhos` e `CharacterVisual.AplicarOPorte`.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Races.Tamanho Tamanho;

    public Appearance Copiar() => new()
    {
        Corpo = Corpo, Tom = Tom, CorPele = CorPele,
        CorJanemba = CorJanemba, CorJanemba2 = CorJanemba2,
        TintasBio448 = TintasBio448 is { Length: EspacoBio448 } tintas ? [.. tintas] : null,
        TintasCorpo481 = TintasCorpo481 is { Length: PaletaCorpo481.Casas } familias ? [.. familias] : null,
        Cabelo = Cabelo, CorCabelo = CorCabelo, CorOlho = CorOlho,
        Roupa = [.. Roupa],   // `PecaDeRoupa` e imutavel: copiar a lista basta
        FormasDeFrost = [.. FormasDeFrost],
        TintasFrost466 = TintasFrost466 is { Length: EspacoFrost466 } frost ? [.. frost] : null,
        // O CLONE HERDA A CHAMA DO DONO, que e o `A.AuraR = AuraR` do `CopyMaker.dm:98`. Esquecer
        // esta linha nao quebra nada: faz o clone nascer com a cor do fallback, calado, e isso so
        // aparece jogando -- este metodo lista campo a campo e e o unico lugar onde isso pode
        // acontecer.
        CorAura = CorAura,
        // O CLONE HERDA TAMBEM A COR DO TIRO -- `A.blastR = blastR` (`CopyMaker.dm:101`), a linha
        // seguinte a da aura no mesmo proc. Esquece-la faria o clone atirar de outra cor que o dono.
        CorKi = CorKi,
        PotencialNaPele = PotencialNaPele,
        ScouterNoRosto = ScouterNoRosto,
        PesosNoCorpo = PesosNoCorpo,
        LuvasDeDreno = LuvasDeDreno,
        BotasDeDreno = BotasDeDreno,
        NoBarco = NoBarco,
        CapaceteDoRelogio = CapaceteDoRelogio,
        Gigante = Gigante,
        SemSangue = SemSangue,
        Corpulento = Corpulento,
        Bebe = Bebe,
        Jovem480 = Jovem480,
        Freeza480 = Freeza480,
        CabeloDoTuffle = CabeloDoTuffle,
        CabeloDeVelho = CabeloDeVelho,
        CorpoDoTuffle = CorpoDoTuffle,
        Tamanho = Tamanho,
    };
}

/// <summary>
/// ============================ O SORTEIO DA COR DO TIRO ============================
/// `blastR/G/B = rand(0,255)` (`CharacterCreation.dm:28-30`), somado na folha de ki
/// (`A.icon += rgb(...)`, `beams.dm:132` e `blasts.dm:56`).
///
/// ============================ E AQUI O `rand(0,255)` PORTA CRU, AO CONTRARIO DA AURA ============================
/// O vizinho <see cref="CorDeAura"/> tem um bloco inteiro explicando por que o numero do DM **nao**
/// se porta pra ca -- e a razao e do SHADER, nao do sorteio: a aura deste port MULTIPLICA a folha
/// pelo tom normalizado, entao a cor guardada tem que ser o RESULTADO da soma do BYOND, e nao a
/// parcela dela. Por isso la mora um `200 +`.
///
/// O tiro nao tem esse problema: o `Ki.gdshader` faz a MESMA operacao que o BYOND (soma), sobre a
/// MESMA folha cinza. A parcela porta como parcela, e somar o 200 aqui de novo seria aplicar duas
/// vezes uma correcao que existe pra outra conta -- e o resultado medido disso e branco em tudo.
/// =============================================================================================================
/// </summary>
public static class CorDoTiro
{
    /// <summary>O sorteio cru do DM: um `rand(0,255)` por canal, sem piso e sem teto artificial.</summary>
    public static Rgb Sortear(ulong semente)
    {
        var r = new Random(unchecked((int)(semente ^ (semente >> 32))));
        return new Rgb((byte)r.Next(0, 256), (byte)r.Next(0, 256), (byte)r.Next(0, 256));
    }

    /// <summary>
    /// A COR A PARTIR DA SEMENTE DE UM CORPO. O `Hash64("tiro")` no meio e o "um gerador por campo"
    /// dos vizinhos -- **e aqui ele e obrigatorio e nao higiene**: sem o sal, a cor do tiro seria
    /// deduzida da cor da aura (mesma semente, mesmo gerador), e todo personagem de chama azul teria
    /// tiro azul. O DM sorteia as duas separadamente e elas nao tem relacao nenhuma.
    /// </summary>
    public static Rgb DeSemente(ulong semente) =>
        Sortear(Jandirus.Core.World.Espaco.Misturar(
            semente, Jandirus.Core.World.Espaco.Hash64("tiro"), 0x3F1C_8A45_67D2_B90EUL));

    /// <summary>
    /// A COR DE UM PERSONAGEM, derivada do que ja o identifica no save -- ver
    /// <see cref="CorDeAura.De"/>, que documenta por que nome + instante de criacao e a dupla certa
    /// e por que a semente dos `Limiares` nao serve.
    /// </summary>
    public static Rgb De(string nome, long criadoEm) =>
        DeSemente(Jandirus.Core.Forms.LimiaresPessoais.SementeDe(nome, criadoEm));
}

/// <summary>
/// ============================ O SORTEIO DA COR DA AURA, COMO NO ORIGINAL ============================
/// O DM sorteia `rand(0,255)` nos tres canais (`CharacterCreation.dm:25-27`) e SOMA o resultado na
/// folha `colorablebigaura` (`ICON_ADD`, `:32-40`). A folha tem tom dominante `c8c8c8` -- 6.278 dos
/// 17.564 pixels --, entao a soma satura pro branco na maioria dos sorteios. **E por isso que a aura
/// mais comum no original e a branca**: nao ha peso nenhum favorecendo o branco, e a consequencia de
/// somar um sorteio medio numa folha que ja esta a 200.
///
/// ============================ MAS O NUMERO DO DM NAO SE PORTA, O RESULTADO SIM ============================
/// Portar `rand(0,255)` cru pra ca daria chamas quase PRETAS. O DM SOMA e este port MULTIPLICA:
/// `Assets/Shaders/Aura.gdshader` faz `cor * i`, e `cor` tem que ser o RESULTADO da soma do DM, nao
/// a parcela dela.
///
/// ============================ E O `i` HOJE VALE 1: A CONCLUSAO SO FICOU MAIS FORTE ============================
/// Este bloco foi escrito quando a folha base era a `colorablebigaura`, cinza com pico em 200/255 --
/// dai o `PicoDaFolha = 0.784` do shader, que normalizava o pixel dominante pra `cor` puro. **A folha
/// base virou a `Aura, Big` por ordem do dono**, e ela e preta com o desenho todo no alfa: o shader
/// entra pelo ramo `forma_no_alfa` e `i` vale 1,0 em TODO pixel, nao so no dominante.
///
/// Ou seja o argumento nao caiu, ele deixou de precisar de aproximacao: onde antes se dizia "no pixel
/// dominante o shader devolve `cor` puro", agora se diz "o shader devolve `cor` puro, ponto" -- que e
/// literalmente o que o `ICON_ADD` saturado do DM produzia. A distribuicao abaixo continua sendo a
/// medida do original e nao mudou uma linha.
/// ==============================================================================================================
///
/// A conta e <c>min(255, 200 + rand(0,255))</c> por canal, e o `200` nao e chute: e a mesma
/// constante que o shader ja nomeia. Media ~247 por canal, ~79% de chance de um canal estourar em
/// 255 e ~49% de os tres estourarem -- metade branca pura, o resto com uma tintura leve. E a
/// distribuicao do original, medida e nao inventada.
/// ==================================================================================================
/// </summary>
public static class CorDeAura
{
    /// <summary>
    /// O TOM DOMINANTE DA FOLHA **DO DM**, em 8 bits: o `c8` de `c8c8c8` da `colorablebigaura`. Ele
    /// existe pra uma coisa so -- reproduzir a DISTRIBUICAO do sorteio original, que satura pro
    /// branco porque o `ICON_ADD` somava em cima de um pixel que ja estava a 200.
    ///
    /// ============================ ELE DEIXOU DE SER "O MESMO NUMERO DO SHADER" ============================
    /// Este comentario dizia que o `Aura.gdshader` guardava este valor normalizado (`0.784`) e que os
    /// dois tinham que mudar juntos. Isso valia enquanto a folha base do PORT era a mesma do DM; ela
    /// virou a `Aura, Big` (ordem do dono), que e preta com o desenho no alfa e nao passa mais pela
    /// normalizacao -- o shader entra pelo ramo `forma_no_alfa` e nem le o `PicoDaFolha` dele.
    ///
    /// Os dois numeros ficaram INDEPENDENTES, entao a regra antiga ("mudam juntos") virou o risco: o
    /// `0.784` do shader agora acompanha a `colorablebigaura` (que so a bancada ainda carrega) e este
    /// 200 acompanha o SORTEIO DO DM, que nao muda porque nenhuma arte do port mudou. Retrabalhar a
    /// folha base daqui pra frente NAO e motivo pra mexer neste valor.
    /// ======================================================================================================
    /// </summary>
    public const int PicoDaFolha = 200;

    /// <summary>
    /// O sorteio, a partir de uma semente qualquer. Ver o cabecalho da classe pra a conta.
    ///
    /// `Random` semeado (e nao um corte de bits da semente) pelo mesmo motivo do
    /// `LimiaresPessoais.Sorteador`: e o gerador que este Core ja usa pra sortear ficha, ele e
    /// estavel entre maquinas e execucoes, e a uniformidade dele nao depende de o misturador ter
    /// avalanche boa nos bits que eu escolhesse cortar.
    /// </summary>
    public static Rgb Sortear(ulong semente)
    {
        var r = new Random(unchecked((int)(semente ^ (semente >> 32))));
        return new Rgb(Canal(r), Canal(r), Canal(r));
    }

    private static byte Canal(Random r) => (byte)Math.Min(255, PicoDaFolha + r.Next(0, 256));

    /// <summary>
    /// (2026-11-14, o pedido 233) A COR INDIVIDUAL MAIS VIVA, NO MESMO TOM -- o dono: *"a cor [...] vem bem fraca"*; perguntado o que
    /// fazer com a cor sorteada clara (metade branca, o resto pastel), respondeu *"Mais vivas, mesmo tom"*. O sorteio NAO muda (a
    /// distribuicao e a do DM, e a raridade e dela): o que muda e a tinta com que a chama do personagem e DESENHADA -- a de carga, a
    /// luz dela e as cenas que mostram a cor da aura (o cliente aplica a conta num lugar so, o `Aura.CorDaChamaDe`). A saturacao e
    /// esticada ate o fim da
    /// faixa do sorteio -- o canal mais fraco possivel (o <see cref="PicoDaFolha"/>, 200) vira zero -- e o brilho sobe ao maximo: cada
    /// canal fica a <c>255 - K * 255 * (max - c) / max</c>, com <c>K = 255 / (255 - 200)</c>. E uma conta afim nos canais, entao o TOM
    /// e o mesmo; o branco (os tres iguais) continua branco, e o quase-branco continua quase-branco -- a raridade nao muda.
    ///
    /// COR FORA DA FAIXA DO SORTEIO SAI COMO ENTROU (algum canal abaixo do <see cref="PicoDaFolha"/>): ela nao veio do sorteio -- e o azul
    /// de reserva do cliente (`Aura.CorDoKiCru`, de quem ainda nao tem ficha) ou uma cor cravada por bancada --, e nela nao ha
    /// compressao nenhuma pra desfazer. Sem esta guarda o azul de reserva viraria um azul escuro que ninguem pediu.
    /// </summary>
    public static Rgb Viva(Rgb cor)
    {
        int max = Math.Max(cor.R, Math.Max(cor.G, cor.B));
        if (Math.Min(cor.R, Math.Min(cor.G, cor.B)) < PicoDaFolha) return cor;
        double k = 255.0 / (255 - PicoDaFolha);
        byte Esticar(byte c) => (byte)Math.Clamp(Math.Round(255 - k * 255.0 * (max - c) / max), 0, 255);
        return new Rgb(Esticar(cor.R), Esticar(cor.G), Esticar(cor.B));
    }

    /// <summary>
    /// A COR A PARTIR DA SEMENTE DE UM CORPO -- a de um personagem salvo ou a de um NPC (que e o
    /// LUGAR onde ele nasceu, e nao um save).
    ///
    /// O `Hash64("aura")` no meio e o mesmo desenho de "um gerador por campo" do
    /// `LimiaresPessoais.Sorteador`: sem ele, dois sistemas que sorteassem da semente crua do mesmo
    /// corpo andariam juntos pra sempre (o NPC de cabelo tal teria sempre a aura tal).
    /// </summary>
    public static Rgb DeSemente(ulong semente) =>
        Sortear(Jandirus.Core.World.Espaco.Misturar(
            semente, Jandirus.Core.World.Espaco.Hash64("aura"), 0xA57E_1B2C_4D3F_9E01UL));

    /// <summary>
    /// A COR DE UM PERSONAGEM, DERIVADA DO QUE JA O IDENTIFICA NO SAVE.
    ///
    /// Sortear na CARGA seria uma cor nova a cada login. Guardar um campo obrigatorio deixaria o
    /// personagem antigo sem resposta. A saida e a que este repo ja usou uma vez, e esta escrita no
    /// cabecalho de <see cref="Jandirus.Core.Forms.LimiaresPessoais.SementeDe"/>: nome + instante de criacao e a
    /// dupla que TODO save tem, e por isso a semente e "reconstruivel se o campo dela se perder num
    /// save antigo".
    ///
    /// NAO SE USA `Limiares.Semente` pra isto, por dois motivos medidos: ela e `0` em save anterior
    /// aos limiares, e na criacao ela e montada com `nome.GetHashCode()` (`GameServer.cs:1629`) --
    /// que o proprio `LimiaresPessoais:296` documenta como randomizado por processo, ou seja NAO
    /// reproduzivel; aquele campo so sobrevive porque foi gravado.
    ///
    /// </summary>
    public static Rgb De(string nome, long criadoEm) =>
        DeSemente(Jandirus.Core.Forms.LimiaresPessoais.SementeDe(nome, criadoEm));

    /// <summary>
    /// (2026-12-11, o pedido 363) A COR DA AURA QUE SEGUE O KI -- o dono: *"sincronize a cor da aura com a cor padrao dos ataques de
    /// ki do personagem, e estranho o a aura ser rosa mas os ataques de ki serem verdes"*; perguntado, escolheu *"Aura segue o ki"*.
    ///
    /// O KI E O SORTEIO CRU DO DM (<see cref="CorDoTiro"/>, um `rand(0,255)` por canal) e a aura mora na FAIXA DA FOLHA (cada canal de
    /// <see cref="PicoDaFolha"/> a 255): cada canal vai a `200 + 55 x c / max`, com `max` o canal mais forte do ki. O mais forte fica
    /// em 255 e os outros descem ate 200 na proporcao deles -- e a conta mais viva do pedido 233 (<see cref="Viva"/>) desfaz
    /// exatamente isso: a chama acesa sai em `255 x c / max`, o ki no brilho maximo, no MESMO tom e na MESMA saturacao. Ki verde
    /// (0,120,50) -> faixa (200,255,223) -> chama (0,255,107); o rosa (200,40,160) -> (255,211,244) -> (255,51,204).
    ///
    /// KI SEM TOM (cinza, branco ou o preto) DA A AURA BRANCA: os tres canais iguais vao a 255. O preto (`max` zero) nao tem
    /// proporcao nenhuma e cai no mesmo branco dos cinzas, sem dividir por zero.
    /// </summary>
    public static Rgb DoKi(Rgb ki)
    {
        int max = Math.Max(ki.R, Math.Max(ki.G, ki.B));
        if (max == 0) return Rgb.Branco;
        byte Levar(byte c) => (byte)Math.Round(PicoDaFolha + (255.0 - PicoDaFolha) * c / max);
        return new Rgb(Levar(ki.R), Levar(ki.G), Levar(ki.B));
    }

    /// <summary>
    /// (2026-12-11, o pedido 363) A COR DA AURA DE UMA FICHA -- o FUNIL UNICO: o cliente (`Aura.CorPessoalDe`), o log de entrada do
    /// servidor e as bancadas leem por aqui, e ninguem le o <see cref="Appearance.CorAura"/> cru. Preenchido, ele e OVERRIDE e ganha
    /// (o NPC, o bicho, os palcos de bancada); nulo -- todo jogador --, a aura vem do <see cref="Appearance.CorKi"/>
    /// (<see cref="DoKi"/>). Sem nenhum dos dois (uma ficha montada na mao) devolve nulo, e quem chama escolhe a reserva: o cliente
    /// pinta o `Aura.CorDoKiCru`.
    /// </summary>
    public static Rgb? DaFicha(Appearance ap) => ap.CorAura ?? (ap.CorKi is { } ki ? DoKi(ki) : (Rgb?)null);
}

/// <summary>
/// UMA PECA VESTIDA: o caminho do sprite e a cor que o jogador escolheu pra ela.
///
/// RECORD STRUCT, e nao classe, de proposito: ela e copiada por valor em `Appearance.Copiar()`,
/// entao tingir a roupa de um clone nao pode alcancar o dono. Com classe, o `[.. Roupa]` copiaria
/// as REFERENCIAS e as duas listas apontariam pras mesmas pecas.
/// </summary>
public readonly record struct PecaDeRoupa(string Caminho, Rgb? Cor, string Cores470 = "")
{
    public PecaDeRoupa(string caminho) : this(caminho, null) { }

    // (2026-12-20, o pedido 470) Uma entrada por familia pintada: indice de 0 a 7 e RRGGBB.
    // A ordem e fixa. A lista e imutavel, portanto copiar o visual ou a roupa da fusao nao compartilha tinta mutavel.
    internal static bool Formato470(string cores, int canais)
    {
        if (cores.Length > 56 || cores.Length % 7 != 0) return false;
        int anterior = -1;
        for (int p = 0; p < cores.Length; p += 7)
        {
            int canal = cores[p] - '0';
            if (canal <= anterior || canal >= canais) return false;
            anterior = canal;
            for (int j = p + 1; j < p + 7; j++)
                if (!char.IsAsciiDigit(cores[j]) && !(cores[j] >= 'A' && cores[j] <= 'F')) return false;
        }
        return true;
    }

    public bool Valida470()
    {
        if (string.IsNullOrEmpty(Cores470)) return true;
        if (Cor != null || !Formato470(Cores470, PaletaRoupa470.Canais(Caminho))) return false;
        for (int p = 0; p < Cores470.Length; p += 7)
        {
            int i = Cores470[p] - '0';
            if (Equals(Cor470(i), PaletaRoupa470.Padrao(Caminho, i))) return false;
        }
        return true;
    }

    public Rgb? Cor470(int i)
    {
        if ((uint)i >= 8 || string.IsNullOrEmpty(Cores470)) return null;
        for (int p = 0; p + 7 <= Cores470.Length; p += 7)
            if (Cores470[p] - '0' == i && int.TryParse(Cores470.AsSpan(p + 1, 6), System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture, out int rgb))
                return new Rgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return null;
    }

    public PecaDeRoupa Pintar470(int i, Rgb? cor)
    {
        if ((uint)i >= (uint)PaletaRoupa470.Canais(Caminho)) return this;
        if (Equals(cor, PaletaRoupa470.Padrao(Caminho, i))) cor = null;
        string anterior = Cores470 ?? "";
        int pos = 0;
        while (pos < anterior.Length && anterior[pos] - '0' < i) pos += 7;
        int fim = pos < anterior.Length && anterior[pos] - '0' == i ? pos + 7 : pos;
        string entrada = cor is { } c ? $"{i}{c.R:X2}{c.G:X2}{c.B:X2}" : "";
        return new PecaDeRoupa(Caminho, null, anterior[..pos] + entrada + anterior[fim..]);
    }

    // SEM CONVERSAO IMPLICITA PRA `string`, de proposito. Ela faria todo consumidor antigo
    // continuar compilando e DESCARTAR a cor em silencio -- que e o unico modo de falha que um
    // compilador nao pega. Quem quer o caminho escreve `.Caminho`.
}

/// <summary>
/// LE AS DUAS FORMAS DO SAVE: a antiga (so o caminho) e a nova (caminho + cor).
///
/// ============================ POR QUE ISTO E OBRIGATORIO ============================
/// Um save gravado antes desta funcionalidade traz `"Roupa": ["res://a.tres", ...]`. Sem este
/// conversor, ler aquilo numa lista de objetos estoura `JsonException` -- e a partir dai a cadeia
/// e brutal: o `CharacterStore.Carregar` captura a excecao e devolve NULO; o `Login` le nulo como
/// "conta nova", monta uma conta vazia e GRAVA POR CIMA do arquivo. O save nao fica ilegivel: fica
/// APAGADO, com os tres personagens dentro.
///
/// Por isso a forma antiga continua sendo aceita pra sempre. Escrever, escreve so a nova.
/// ====================================================================================
/// </summary>
public sealed class PecaDeRoupaConverter : System.Text.Json.Serialization.JsonConverter<List<PecaDeRoupa>>
{
    public override List<PecaDeRoupa> Read(ref System.Text.Json.Utf8JsonReader r, Type t,
                                           System.Text.Json.JsonSerializerOptions o)
    {
        var fora = new List<PecaDeRoupa>();
        if (r.TokenType != System.Text.Json.JsonTokenType.StartArray) return fora;

        while (r.Read() && r.TokenType != System.Text.Json.JsonTokenType.EndArray)
        {
            if (r.TokenType == System.Text.Json.JsonTokenType.String)
            {
                // FORMA ANTIGA: a peca era so o caminho, e nao havia cor pra guardar.
                fora.Add(new PecaDeRoupa(r.GetString() ?? "", null));
                continue;
            }
            if (r.TokenType != System.Text.Json.JsonTokenType.StartObject) { r.Skip(); continue; }

            string caminho = "";
            Rgb? cor = null;
            string familias = "";
            while (r.Read() && r.TokenType != System.Text.Json.JsonTokenType.EndObject)
            {
                if (r.TokenType != System.Text.Json.JsonTokenType.PropertyName) continue;
                string campo = r.GetString() ?? "";
                r.Read();
                if (string.Equals(campo, nameof(PecaDeRoupa.Caminho), StringComparison.OrdinalIgnoreCase))
                    caminho = r.GetString() ?? "";
                else if (string.Equals(campo, nameof(PecaDeRoupa.Cor), StringComparison.OrdinalIgnoreCase))
                    cor = r.TokenType == System.Text.Json.JsonTokenType.Null
                        ? null
                        : System.Text.Json.JsonSerializer.Deserialize<Rgb>(ref r, o);
                else if (string.Equals(campo, nameof(PecaDeRoupa.Cores470), StringComparison.OrdinalIgnoreCase)
                         && r.TokenType == System.Text.Json.JsonTokenType.String)
                    familias = r.GetString() ?? "";
                else r.Skip();
            }
            if (caminho.Length == 0) continue;
            var peca = new PecaDeRoupa(caminho, cor, familias);
            fora.Add(peca.Valida470() ? peca : new PecaDeRoupa(caminho, cor));
        }
        return fora;
    }

    public override void Write(System.Text.Json.Utf8JsonWriter w, List<PecaDeRoupa> v,
                               System.Text.Json.JsonSerializerOptions o)
    {
        w.WriteStartArray();
        foreach (PecaDeRoupa p in v)
        {
            w.WriteStartObject();
            w.WriteString(nameof(PecaDeRoupa.Caminho), p.Caminho);
            w.WritePropertyName(nameof(PecaDeRoupa.Cor));
            if (p.Cor is { } c) System.Text.Json.JsonSerializer.Serialize(w, c, o);
            else w.WriteNullValue();
            if (!string.IsNullOrEmpty(p.Cores470)) w.WriteString(nameof(PecaDeRoupa.Cores470), p.Cores470);
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }
}
