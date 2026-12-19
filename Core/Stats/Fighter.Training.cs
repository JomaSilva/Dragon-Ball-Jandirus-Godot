namespace Jandirus.Core.Stats;

/// <summary>
/// COMO O PODER CRESCE. Cada atividade do jogo tem a sua porta aqui, e todas passam pelo
/// mesmo funil:
///
///     base fixa x raca/classe x MARCO      (BpGainBase -- nunca o proprio BP)
///       x taxa global x ritmo da atividade x Egains x peso x gravidade
///       -> CapCheck -> BP
///
/// Duas coisas explicam o desenho:
///
///  1) O ganho NAO escala com o BP proprio. Antes escalava, e ai quem era forte enriquecia
///     mais rapido: bola de neve. Hoje o crescimento e LINEAR dentro do patamar, e so um
///     MARCO (virar Super Saiyajin, forma perfeita, Golden) muda de patamar.
///  2) O CapCheck e a unica porta de entrada do BP. Nada aqui escreve `BP +=` sem passar por
///     ele -- excecao unica e declarada: o Zenkai, que e recompensa, nao treino.
///
/// PROBABILIDADE: todo `prob()` recebe o gerador de fora. Ganho de BP e autoridade do
/// servidor; sorteio escondido num objeto e sorteio que ninguem reproduz num teste.
/// </summary>
public sealed partial class Fighter
{
    // (2026-12-16, o pedido 407) So a etapa e seu tempo vao no save. O servidor habilita o relogio na ficha do jogador.
    // Nao ha marca de data: desligar, trocar de corpo ou receber varios golpes no mesmo tique nao cria horas de treino.
    public int etapaDeTreino = -1;
    public double segundosDeTreino;
    private bool _treinoDeJogador;
    private bool _atividadeNoPasse;

    private static int EtapaPeloBp(double bp) => bp switch
    {
        < Forms.Catalogo.PortaSsj1 => 0,
        < Forms.Catalogo.PortaSsj2 => 1,
        < Forms.Catalogo.PortaSsj3 => 2,
        < Forms.Catalogo.PortaSsj4 => 3,
        _ => 4,
    };

    private static double PortaDeTreino(int etapa) => etapa switch
    {
        -1 => 0,
        0 => Forms.Catalogo.PortaSsj1,
        1 => Forms.Catalogo.PortaSsj2,
        2 => Forms.Catalogo.PortaSsj3,
        _ => Forms.Catalogo.PortaSsj4,
    };

    private static double DuracaoDeTreino(int etapa) => etapa switch { 0 => 24 * 3600, >= 1 and <= 3 => 32 * 3600, _ => 0 };

    [System.Text.Json.Serialization.JsonIgnore]
    public double SegundosAteLiberarTreino => Math.Max(0, DuracaoDeTreino(etapaDeTreino) - segundosDeTreino);

    // (2026-12-16, o pedido 407) Uma vez no save antigo, reconhecer a parte ja vencida. Nascer acima de uma porta
    // dispensa as etapas de baixo, sem inventar tempo na atual. Regredir ou saltar de faixa tambem troca o relogio.
    public void IniciarRitmoDeTreino(bool nascimento = false)
    {
        if (_treinoDeJogador && !nascimento) return;
        _treinoDeJogador = true;
        bool antigo = !nascimento && etapaDeTreino == -1;
        int etapa = EtapaPeloBp(BP);
        if (nascimento || etapaDeTreino != etapa || !double.IsFinite(segundosDeTreino)) segundosDeTreino = 0;
        etapaDeTreino = etapa;
        segundosDeTreino = Math.Clamp(segundosDeTreino, 0, DuracaoDeTreino(etapa));
        if (antigo && etapa < 4) CreditarSalaOuLegado(BP, PortaDeTreino(etapa - 1));
    }

    private void AcompanharEtapa()
    {
        int atual = EtapaPeloBp(BP);
        if (atual == etapaDeTreino) return;
        etapaDeTreino = atual;
        segundosDeTreino = 0;
    }

    // (2026-12-16, o pedido 407) Cada fracao da etapa treinada na Sala abate a mesma fracao do minimo fora.
    // Creditar so o que entrou, sem recontar o BP ao sair e entrar outra vez.
    private void CreditarSalaOuLegado(double depois, double antes)
    {
        int etapa = EtapaPeloBp(depois);
        double inicio = PortaDeTreino(etapa - 1);
        if (etapa != etapaDeTreino) { etapaDeTreino = etapa; segundosDeTreino = 0; }
        if (etapa >= 4) return;
        double parte = (depois - Math.Max(antes, inicio)) / (PortaDeTreino(etapa) - inicio);
        segundosDeTreino = Math.Min(DuracaoDeTreino(etapa), segundosDeTreino + Math.Clamp(parte, 0, 1) * DuracaoDeTreino(etapa));
    }

    public void ContarTreino(double segundos)
    {
        if (!_treinoDeJogador || zoneMasteryMult > 1 || NeoTuffle || tuffle_bp_roubado > 0 || !(segundos > 0)) return;
        AcompanharEtapa();
        segundosDeTreino = Math.Min(DuracaoDeTreino(etapaDeTreino), Math.Round(segundosDeTreino + segundos, 6));
    }

    // (2026-12-16, o pedido 407) Chamada uma vez por ficha a 5 Hz. A troca inclui as pausas curtas de recuperacao.
    public void PassoDoTreino(double segundos, bool emTroca)
    {
        bool treinou = _atividadeNoPasse || emTroca;
        _atividadeNoPasse = false;
        if (treinou) ContarTreino(segundos);
    }

    // (2026-12-16, o pedido 407) Nao mexe em BP existente nem no corte antes do Vegeta. Mesmo com o tempo completo
    // um unico pagamento nao compra duas etapas. As portas sao de BP base, independentes da forma e da supressao.
    private double LimitarAoTempoDeTreino(double ganho)
    {
        // (2026-12-16, o pedido 409) O tempo minimo corre desde o nascimento, inclusive com o corte da saga.
        if (!(CorteDaSaga.Ligado || CorteDaSaga.DepoisDeVegeta) || ganho <= 0) return ganho;
        AcompanharEtapa();
        int limite = etapaDeTreino + (SegundosAteLiberarTreino > 0 ? 0 : 1);
        if (limite >= 4) return ganho;
        return Math.Min(ganho, Math.Max(0, PortaDeTreino(limite) - 1 - BP));
    }

    private double AplicarRitmoDeTreino(double ganho, bool ativo)
    {
        if (!_treinoDeJogador) return ganho;
        AcompanharEtapa();
        if (zoneMasteryMult > 1)
        {
            CreditarSalaOuLegado(BP + ganho, BP);
            return ganho;
        }
        _atividadeNoPasse |= ativo;
        // (2026-12-16, o pedido 409) Manter o percentual do administrador antes do Vegeta, respeitando a porta.
        if (!CorteDaSaga.DepoisDeVegeta) return LimitarAoTempoDeTreino(ganho);
        double fator = FatorDoPerfil407(Math.Min(etapaDeTreino, 3));
        // (2026-12-16, o pedido 416) Reduzir o treino externo de todos os perfis ate 5 bilhoes, sem mudar o tempo minimo.
        fator *= etapaDeTreino switch { 0 => 0.51, 1 => 0.58, 2 => 0.64, 3 => 0.65, _ => 1d };
        double ajustado = Math.Min(ganho * fator, Math.Max(0, relBPmax - BP));
        return LimitarAoTempoDeTreino(ajustado);
    }

    // (2026-12-16, o pedido 407) Fatores de treino por etapa do ensaio ep02 do pedido 405.
    // O perfil e do corpo. Transformar ou suprimir o poder nao muda a linha da tabela.
    private double FatorDoPerfil407(int etapa)
    {
        // VirarAndroide conserva a classe humana. A raca na ficha so muda de Human para Android ao relogar.
        string raca = Race;
        if (raca == "Human" && (AndroideAbsorcao || AndroideInfinito)) raca = "Android";
        if (raca == "Android" && AndroideAbsorcao == AndroideInfinito) return 1;

        // No Bio do tanque a amostra humana representa o corpo sem sangue Saiyajin, inclusive no save antigo.
        if (Races.BioAndroids.EhBio(raca)) raca = Races.BioAndroids.Raca;
        var (primeira, segunda, terceira, quarta) = (raca, Class) switch
        {
            ("Alien", "None") => (0.2892033733031071, 9.054251234734853, 13.810055671018835, 27.28637600831066),
            ("Android", "Ancient Hermit") when AndroideAbsorcao => (0.06438535695541579, 3.2850164256384518, 2.541623897560502, 2.691130383986087),
            ("Android", "Normal") when AndroideAbsorcao => (0.06394950508831465, 3.2622141228029937, 2.5365084454799263, 2.685718875799238),
            ("Android", "Peak Human") when AndroideAbsorcao => (0.048135594231579544, 2.551437885298746, 1.9255441803319362, 2.0388122443059333),
            ("Android", "Triclops Descendant") when AndroideAbsorcao => (0.10018237342564545, 4.9725267074134925, 3.7952284200327386, 4.018481422569809),
            ("Android", "Ancient Hermit") when AndroideInfinito => (1.0, 3.018678878227099, 2.3899619088785933, 2.5305474009946987),
            ("Android", "Normal") when AndroideInfinito => (1.0, 3.3241291150908854, 2.6344656979698295, 2.789433121042609),
            ("Android", "Peak Human") when AndroideInfinito => (1.0, 2.0099743492687003, 1.5753168634199277, 1.6679830738496815),
            ("Android", "Triclops Descendant") when AndroideInfinito => (1.0, 3.62969534350375, 2.860163341439225, 3.0284102494187874),
            ("Arlian", "None") => (0.1643783593874556, 6.398752505056399, 7.40290852040935, 7.838391881761991),
            (Races.BioAndroids.Raca, "" or "None") when bio_lab_born && !Races.SangueDoBio.TemSaiyajin(this) =>
                (0.11012196683901425, 3.732005101012806, 5.577521569122444, 11.020258309708934),
            (Races.BioAndroids.Raca, "" or "None") when bio_lab_born && Races.SangueDoBio.TemSaiyajin(this) =>
                (0.12643751069987064, 2.1044082741680437, 2.595065492019474, 2.7477159599103294),
            ("Demigod", "Demigod") => (0.08751806699588148, 2.197286814127961, 1.2239186682895715, 1.2959107472296212),
            ("Demigod", "Genie") => (0.04507899677504206, 0.8747062298175885, 0.6862063154934733, 0.7267747130201866),
            ("Demigod", "Ogre") => (0.042337184992809494, 1.005723543634808, 0.6341820094282291, 0.6714868335167475),
            ("Demon", "None") => (0.011631332113806115, 1.2793105633235955, 1.4776301440891926, 1.5645504350525854),
            ("Frost Demon", "Frost Demon") => (0.020830095538520034, 3.7757223087737204, 8.140092912907631, 16.083487634682836),
            ("Frost Demon", "Mutant Frost Demon") => (1.0, 2.823796425204613, 4.772620205406374, 9.429919331385353),
            ("Gray", "Gray") => (0.11834271487151049, 2.073696183745434, 2.0516211745022375, 2.1723068240826966),
            ("Gray", "Hermano") => (0.11366914199778952, 1.9926348366381519, 1.9449399916428272, 2.0593477495771744),
            (Races.Filhos.MeioSaiyajin, "Future Lineage") => (0.028272632154315667, 0.34198967994560214, 0.6369745106033694, 0.6744425257174205),
            (Races.Filhos.MeioSaiyajin, "New Generation") => (0.060913266740146334, 0.7240698382354416, 1.2725132517710493, 1.3473651954154635),
            (Races.Filhos.MeioSaiyajin, "Prodigial") => (0.1365761222741858, 1.6956018139946538, 2.239525084688603, 2.371261545384279),
            ("Heran", "Epsilon") => (0.012181553962089642, 1.8348843579580647, 3.9784526954745827, 7.860772006151409),
            ("Heran", "Low-Class") => (0.018231318911724564, 1.2964416374104946, 2.8558420079380094, 5.6426720042342),
            ("Heran", "Omega") => (0.007505285095137509, 1.4410438655451032, 3.1160568856396993, 6.156815499822892),
            ("Human", "Ancient Hermit") => (0.19942816680316244, 6.500946063915275, 9.535921481366492, 18.841383838900366),
            ("Human", "Normal") => (0.16535337690175056, 5.432297722923706, 8.196573832339157, 16.195079198290113),
            ("Human", "Peak Human") => (0.12645194250870223, 4.2856040084989395, 6.229383482658127, 12.308221049165565),
            ("Human", "Triclops Descendant") => (0.19534482685339577, 6.360930756403546, 9.411617064240307, 18.595814419882586),
            ("Kai", "Golden Apple") => (0.06836853430814556, 5.14055924188482, 2.562560866826908, 2.71329711690227),
            ("Kai", "Normal") => (0.20356290617467382, 5.513820843360946, 2.635634257471951, 2.785916095216074),
            ("Kanassa", "None") => (0.04184612132526942, 0.7813831541009357, 0.7725573388596206, 0.817903534369917),
            ("Majin", "Corrupted Majin") => (0.0009523428828474426, 1.8052253526594395, 3.89088077517567, 7.687737124288449),
            ("Majin", "Majin") => (0.017526736159930275, 3.669806930651218, 7.909682588707306, 15.628235373147009),
            ("Makyo", "None") => (0.03166975816454131, 2.034961856330298, 2.364186734850953, 2.503254867232526),
            ("Meta", "None") => (0.03885447867916002, 1.9534653156920925, 2.2777068723711387, 2.411688428196766),
            ("Namekian", "Demon clan") => (0.13143159331479087, 4.403679712910226, 6.533739872763618, 12.909586464823038),
            ("Namekian", "Dragon clan") => (0.1895075531866137, 6.212381708489827, 9.121514807424887, 18.022596235305244),
            ("Namekian", "Warrior clan") => (0.06629485831202885, 2.246065283426301, 4.085203650303635, 8.071686860326068),
            ("Saibaman", "None") => (0.06762087515298508, 3.5271157288566886, 4.089973421611635, 4.33056419294674),
            ("Saiyan", "Elite") => (0.04538683591840641, 0.5656885286340347, 1.0221421463853646, 1.082267521445965),
            ("Saiyan", "Legendary") => (0.023908015397517052, 0.04959483064372636, 0.07818016446445997, 0.16555812316347582),
            ("Saiyan", "Legendary Primal Saiyan") => (0.017353398155917084, 0.3645523155704803, 0.4062717209716314, 0.43017051333800255),
            ("Saiyan", "Low-Class") => (0.030626698200966394, 1.302355671158356, 2.40399427513143, 2.5454117654684123),
            ("Saiyan", "Normal") => (0.04213745399715937, 0.533856106305254, 0.9810665783409978, 1.0387776754521152),
            ("Saiyan", "Normal Primal Saiyan") => (0.047528520011635475, 0.5881155015419718, 1.0562009307202638, 1.11833010587746),
            ("Saiyan", Forms.Catalogo.ClasseRose) when SaiyanLineage != "Primal Saiyan" =>
                (0.037495180259538824, 0.4599643595861107, 0.8497722290487562, 0.8997588817986443),
            ("Saiyan", Forms.Catalogo.ClasseRose) when SaiyanLineage == "Primal Saiyan" =>
                (0.05376825766076533, 0.6479563861456827, 1.1539196006530756, 1.2217984442319225),
            ("Shapeshifter", "None") => (0.046782769138046985, 2.9503565527775404, 3.4182642427940073, 3.6193421540602144),
            ("Tsujin", "None") => (0.35430737252548467, 8.49643301045219, 4.666152760453673, 4.940641368899189),
            ("Yardrat", "None") => (0.22805253616317814, 6.4911218989482045, 3.9358914299948857, 4.167422275455734),
            // Fora dos perfis medidos, preservar a taxa anterior.
            _ => (1.0, 1.0, 1.0, 1.0),
        };
        double perfil = etapa switch { 0 => primeira, 1 => segunda, 2 => terceira, 3 => quarta, _ => 1 };
        return perfil * CorrecaoDeTreino417(raca, Class, etapaDeTreino, bio_lab_born && Races.SangueDoBio.TemSaiyajin(this));
    }

    // =====================================================================
    // MARCOS
    // =====================================================================
    /// <summary>
    /// Rompeu um patamar. Devolve o novo multiplicador quando ele SUBIU (pro chamador
    /// anunciar), ou 0 quando o marco ja era conhecido ou nao vale mais que o atual.
    /// </summary>
    public double ReachMilestone(string tag)
    {
        double m = Milestones.Valor(tag);
        if (m == 0 || !bp_milestones_done.Add(tag)) return 0;
        if (m <= bp_milestone_mult) return 0;
        bp_milestone_mult = m;
        return m;
    }

    /// <summary>
    /// (2026-10-30, o pedido 184) O VALOR DE UM MARCO JA PAGO SUBIU (o dono dobrou os do ki divino pra cima): o ganho vai ao MAIOR valor de
    /// hoje entre as etiquetas que o personagem ja rompeu. So SOBE, e devolve o novo multiplicador quando subiu (pro chamador avisar), ou 0.
    /// Quem chama e o login (`GameServer.RevisarOsMarcosNoLogin`): o save de antes guarda o ganho com o valor velho, e o `ReachMilestone` nao
    /// paga de novo uma etiqueta que ja esta na ficha.
    /// </summary>
    public double ReajustarOsMarcos()
    {
        double maior = 0;
        foreach (string t in bp_milestones_done) maior = Math.Max(maior, Milestones.Valor(t));
        if (maior <= bp_milestone_mult) return 0;
        bp_milestone_mult = maior;
        return maior;
    }

    /// <summary>
    /// Marcos de ASCENSAO, pras racas que nao tem forma: o degrau e o proprio BPBoost.
    ///
    /// (2026-10-23) NAS PORTAS DA RAMPA DO DONO, e nao nos 5/10/20 do DM (`LinearGain.dm:48-51`). Os valores sao os do DM (x2, x3, x4 --
    /// as etiquetas tambem, que vao pro save); o que mudou foi ONDE eles caem, e por decisao minha: os 5/10/20 eram calibrados pra
    /// Ascensao do DM, que chegava a 5x logo depois da porta do SSJ1 (~1,7 milhao). Na rampa do dono (`Races.Ascensao`) o 5x so viria
    /// aos ~646 milhoes, o 10x a ~1,08 bilhao e o 20x nunca (o teto e 16x) -- a raca sem escada treinaria a x1 enquanto o Saiyajin do
    /// mesmo BP ja treina a x2. Nas portas da rampa os marcos caem onde caem os do Saiyajin: x2 na do SSJ1 (o `ssj`), x3 na do SSJ2
    /// (o `ssj2`), x4 na do SSJ3 (o `ssj3`) -- o "proporcionalmente" do pedido, no ganho.
    /// </summary>
    public double CheckAscensionMilestone()
    {
        bool doDm = Races.Ascensao.MarcosNoDegrauDoDmDeTeste;
        // (2026-10-30, o pedido 184) A ASCENSAO DIVINA (o pedido 183) TEM OS MARCOS DO NIVEL DELA: o do SSG (x8) e o do Blue (x10), os do ki
        // divino e do Blue do Saiyajin -- "todas as formas e ascenscoes desses niveis". O x12 do Blue Kaio-ken e do servidor (aos 50% de
        // maestria divina: `GameServer.MarcosDeForma`).
        if (!doDm && BPBoost >= Races.Ascensao.NoKiDoBlue) return ReachMilestone(Milestones.AscensaoBlue);
        if (!doDm && BPBoost >= Races.Ascensao.NoKiDivino) return ReachMilestone(Milestones.AscensaoDeus);
        if (BPBoost >= (doDm ? 20 : Races.Ascensao.NaPortaDoSsj3)) return ReachMilestone("asc20");
        if (BPBoost >= (doDm ? 10 : Races.Ascensao.NaPortaDoSsj2)) return ReachMilestone("asc10");
        if (BPBoost >= (doDm ? 5 : Races.Ascensao.NaPortaDoSsj1)) return ReachMilestone("asc5");
        return 0;
    }

    // =====================================================================
    // TREINO
    // =====================================================================
    // (2026-12-15, o pedido 399) A trava pode desligar a camara entre a queda e o pagamento do treino.
    // Guardar tambem o peso efetivo e o veto por excesso, que dependem da gravidade sentida na hora.
    public readonly record struct CargaDeTreino(double Fator, double Peso, double Restricao, bool Excessiva);
    public CargaDeTreino CargaAtualDoTreino() => new(FatorDaGravidade(), weight, BPrestriction, DemaisPraTreinar());

    /// <summary>
    /// Treinar (o verbo Train). O `mult` vem do laco: treinar bem, virando pra outra direcao
    /// a cada golpe, rende mais que socar o mesmo lado.
    /// </summary>
    public void TrainGain(Random rng, double mult = 1, CargaDeTreino? cargaDaLuta = null)
    {
        var carga = cargaDaLuta ?? CargaAtualDoTreino();
        if (carga.Excessiva) return;   // (2026-10-23) peso acima de 8x o limite do corpo (2026-10-27: ou a gravidade acima de 4x a maestria): o T nao rende nada
        if (mult == 0) mult = 1;
        mult *= GainKnobs.GlobalTrainGain * zoneGainMult * racialGanhoDeTreino;   // (v0.4.0) o Persistence -- `Fighter.racialGanhoDeTreino`

        // (2026-10-16) O LUGAR MULTIPLICA A ATIVIDADE: a gravidade efetiva na parcela da atividade, que ja levava o peso e a zona. E
        // o numero do painel -- ver `FatorDaGravidade`.
        double lugar = carga.Fator;

        if (BP < relBPmax)
        {
            // empurraozinho pra quem esta comecando do zero absoluto
            if (BP < 10 && (KiUnlockPercent == 1 || DmMath.Prob(rng, 25)) && DmMath.Prob(rng, 10)) BP += 1;

            double amount = BpGainBase() * GainKnobs.BPTick * TrainMod * Egains * carga.Peso * (1.0 / 9) * mult * lugar;

            // (2026-12-10, o pedido 364) O ACUMULADOR ESCONDIDO DO DM SAIU DAQUI (o `tmp_activ_gains`, que o passe de T enchia e o golpe
            // seguinte pagava ate 25x): era ele o "aquecimento" que os jogadores sentiam. O de verdade e o `AquecimentoDoTreino`, no fim do arquivo.

            // (2026-10-26) O POTENCIAL NAO PINGA MAIS: o ganho GUARDA uma parte no banco -- ver `GanhoDeAtividade`
            BP += GanhoDeAtividade(CapCheck(amount));
        }

        if (DmMath.Prob(rng, 10)) maxstamina += 0.01 * carga.Peso;
        if (baseKi <= baseKiMax)
            baseKi += KiCapCheck(0.001 * TrainMod * carga.Restricao * KiMod * baseKiMax / Math.Max(baseKi, 1e-9));
    }

    /// <summary>Meditar. Rende menos por tick que treinar, mas nao custa folego.</summary>
    public void MedGain(Random rng, double multi = 1)
    {
        if (DemaisPraTreinar()) return;   // (2026-10-23) ...nem a meditacao
        if (multi == 0) multi = 1;
        double lugar = FatorDaGravidade();   // (2026-10-16) a gravidade multiplica a meditacao tambem (a atividade) -- ver `FatorDaGravidade`

        if (BP < relBPmax)
        {
            if (BP < 10 && (KiUnlockPercent == 1 || DmMath.Prob(rng, 12)) && DmMath.Prob(rng, 11)) BP += 1;

            // 1/24 = 24 horas pra chegar num dado teto a 1x. (A meditacao NAO leva o
            // multiplicador de zona -- so o treino e o spar levam. E assim no DM.)
            // (2026-10-13) MEDITAR RENDE MENOS QUE TREINAR, nas duas parcelas -- ver `GainKnobs.MeditarRende`.
            double amount = CapCheck(BpGainBase() * GainKnobs.BPTick * GainKnobs.GlobalMedGain * multi
                                     * Egains * MedMod * (1.0 / 24) * GainKnobs.MeditarRende * lugar);

            BP += GanhoDeAtividade(amount);   // (2026-10-26) e o potencial nao pinga mais -- ver `GanhoDeAtividade`
        }

        if (baseKi <= baseKiMax)
            baseKi += KiCapCheck(0.005 * MedMod * BPrestriction * KiMod * baseKiMax / Math.Max(baseKi, 1e-9));
    }

    /// <summary>
    /// Trocar golpes. E o ganho mais rapido do jogo por design -- lutar de verdade ensina
    /// mais que socar o ar -- e o unico que passa pela TECNICA (Etechnique).
    ///
    /// (2026-10-28, o pedido 148) <paramref name="soOBp"/>: so o BP. A reserva da luta entre jogadores paga assim (`GameServer.Ganhos.cs`) --
    /// ela nao e um golpe, e com a maestria de gravidade e o folego de cada golpe a luta em gravidade acostumaria o corpo duas vezes mais depressa.
    /// (2026-12-06, o pedido 296) A reserva da luta contra NPC paga do mesmo jeito.
    /// </summary>
    public void AttackGain(Random rng, double mult = 1, bool soOBp = false, bool recebido = false)
    {
        if (DemaisPraTreinar()) return;   // (2026-10-23) ...nem a luta
        if (mult == 0) mult = 1;
        mult *= GainKnobs.GlobalSparGain * zoneGainMult;
        // (2026-12-10, o pedido 364) ...e sem o acumulador escondido do DM: o aquecido de verdade entra pelo `GameServer.FatorDaLuta`

        // lutar em gravidade alta tambem acostuma o corpo, so que devagar -- (2026-10-28, o pedido 143) e 3x mais devagar, ver `GravGain`;
        // (2026-12-07, o pedido 311) e abaixo de 10x de maestria 10x mais depressa, pelo mesmo `MaestriaDepoisDoPasso` do passe
        double gravidade = Planetgrav + gravmult;
        // (2026-10-28, o pedido 146) e para no teto de 300x (`GainKnobs.MaestriaMaximaDaGravidade`), como o passe do `GravGain`
        if (!soOBp && gravidade > GravMastered && GravMastered < GainKnobs.MaestriaMaximaDaGravidade)
            GravMastered = Math.Min(MaestriaDepoisDoPasso(0.00001 * gravidade * GravMod * GainKnobs.GlobalGravGain / GainKnobs.LentidaoDaMaestria),
                                    GainKnobs.MaestriaMaximaDaGravidade);

        if (BP < relBPmax)
        {
            if (BP < 10 && (KiUnlockPercent == 1 || DmMath.Prob(rng, 50))
                && DmMath.Prob(rng, 1) && DmMath.Prob(rng, 50)) BP += 1;

            // (2026-10-16) a gravidade multiplica a luta -- ver `FatorDaGravidade`. (2026-10-26) E o potencial nao pinga mais: o soco
            // GUARDA uma parte no banco -- ver `GanhoDeAtividade`.
            double lugar = FatorDaGravidade();
            // (2026-12-16, o pedido 412) Sofrer golpes parado continua pagando o ganho antigo, mas nao tempo de atividade.
            double pago = CapCheck(GainKnobs.BPTick * BpGainBase() * Etechnique * SparMod * Egains * weight * mult * lugar);
            BP += GanhoDeAtividade(pago, ativo: !recebido && !soOBp);
        }

        if (!soOBp && DmMath.Prob(rng, 20)) maxstamina += 0.01 * weight;
    }

    /// <summary>
    /// Soltar ki. Tem um freio proprio: o PRIMEIRO tiro de cada janela rende metade, e os
    /// seguintes dentro da mesma janela rendem cada vez menos -- e o que impede farmar BP
    /// segurando o botao de blast.
    /// </summary>
    public void BlastGain(Random rng, double mult = 1, bool ignoreMinuteshot = false)
    {
        if (DemaisPraTreinar()) return;   // (2026-10-23) ...nem o ki
        if (mult == 0) mult = 1;
        mult *= zoneGainMult;

        double amount = GainKnobs.BPTick * BpGainBase() * Ekiskill * Egains * mult * FatorDaGravidade();   // (2026-10-16) o lugar multiplica
        double kamount = 0.055 * BPrestriction * KiMod * baseKiMax / Math.Max(baseKi, 1e-9);

        // DEFEITO VIVO PORTADO 1:1: gainscale e DIVISOR aqui, e MULTIPLICADOR nos alvos de
        // treino. Como ele cai a 0,5 pra quem esta no topo do servidor, dividir por ele
        // DOBRA o ganho de quem ja e o mais forte -- o oposto do que o nome sugere.
        double gainscale = Math.Max(1 - BP / Math.Max(GainKnobs.TopBP, 1), 0.5);
        if (DmMath.Prob(rng, 15)) gainscale = 1;

        // variar a direcao dos tiros conta como treino ativo
        if (lastdir != dir) { missedtrain = 0; lastdir = dir; }
        else missedtrain++;

        amount /= gainscale * (1 + DmMath.Ln(Math.Max(1, missedtrain)));
        // (2026-12-10, o pedido 364) ...e sem o acumulador escondido do DM, que o tiro enchia e o de direcao trocada pagava -- ver `AquecimentoDoTreino`

        if (!minuteshot || ignoreMinuteshot)
        {
            minuteshot = true;
            minuteshot_ig_ki = 1;
            amount *= 0.5;
            kamount *= 0.15;
            // DEFEITO VIVO PORTADO 1:1: o DM aplica o ganho de Ki base AQUI e de novo logo
            // abaixo -- o primeiro tiro de cada janela rende Ki base DOBRADO.
            if (baseKi <= baseKiMax && kamount != 0) baseKi += KiCapCheck(kamount);
        }
        else
        {
            minuteshot_ig_ki += 2;
            double detractor = DmMath.Log(1.3, Math.Max(2, minuteshot_ig_ki));
            amount *= 0.18 / detractor;
            kamount *= 0.2 / detractor;
        }

        if (baseKi <= baseKiMax && kamount != 0) baseKi += KiCapCheck(kamount);

        if (BP < relBPmax && amount != 0) BP += GanhoDeAtividade(CapCheck(amount));
    }

    /// <summary>
    /// Voar treina o corpo devagar -- o ganho mais fraco do jogo (`Movement.dm:6-11`).
    ///
    /// PAGA TODO TIQUE EM QUE SE VOA, parado ou nao, e isso NAO e descuido do port: o `lastloc` do
    /// original e declarado LOCAL ao proc (`var/lastloc` dentro do `Flight_Gain()`), entao ele nasce
    /// nulo em toda chamada e o `lastloc != loc` e sempre verdadeiro. A guarda "so quando sai do
    /// lugar" que o nome promete nunca funcionou no BYOND. Quem chama e que da a cadencia de 5 Hz
    /// do `Stats()` -- ver `GameServer.Voo.TickDoVoo`.
    ///
    /// A LINHA DO KI FICA FORA DO GATE DE PROPOSITO (e 1:1 com o DM): o `baseKi` sobe mesmo com o BP
    /// no teto, entao voar continua rendendo pra quem ja esta capado.
    /// </summary>
    public void FlightGain()
    {
        if (BP < relBPmax) BP += GanhoDeAtividade(CapCheck(BpGainBase() * GainKnobs.BPTick * (1.0 / 24)), ativo: false);
        if (baseKi <= baseKiMax)
            baseKi += KiCapCheck(0.001 * KiMod * baseKiMax / Math.Max(baseKi, 1e-9));
    }

    /// <summary>Nadar, idem -- so conta quando muda de direcao.</summary>
    public void SwimGain()
    {
        if (BP < relBPmax) BP += GanhoDeAtividade(CapCheck(BpGainBase() * GainKnobs.BPTick * (1.0 / 30)));
    }

    // =====================================================================
    // GRAVIDADE
    // =====================================================================
    /// <summary>
    /// QUANTO A GRAVIDADE MULTIPLICA O TIQUE -- a gravidade de verdade do chao (o planeta mais o campo de maquina), nunca abaixo
    /// de 1: o espaco (gravidade zero) nao zera o treino, so nao ajuda. Multiplica a parcela da ATIVIDADE no treino, na meditacao,
    /// na luta e no ki (o potencial nao pinga mais: ver <see cref="GanhoDeAtividade"/>). Parado nao se
    /// ganha nada em gravidade nenhuma: ela multiplica o que a atividade paga, e quem nao faz nada nao recebe nada pra multiplicar.
    ///
    /// ============================ ELA SO SOMAVA, E SOMAVA QUASE NADA (dono, 2026-10-16) ============================
    /// *"em 1x gravidade diz 4,8x e em 10x diz 15,63x oq daria uma grande diferença, pq eu lembro q no DM esses valores
    /// realmente multiplicavam o bp gain e aqui deveria ser assim tb"*. O `Grav_Gain` do DM e uma parcela A PARTE --
    /// `gravidade/1500` da base por chamada -- e la ela pesava: o treino pagava no maximo a cada 4 s (`trainproc`, o
    /// `spawn(40)`) e a gravidade umas 8 vezes por segundo (o `statify` a chama duas vezes por volta, `sleep(3)`), entao 10x
    /// rendia ~+50% e 100x ~6x o treino. Aqui o treino paga a 5 Hz e a parcela da gravidade ficou no mesmo tique: em 10x ela
    /// era +2% do treino, enquanto o painel dizia "10x". DIVERGENCIA DECLARADA: a gravidade agora MULTIPLICA, e o painel
    /// (`MultiplicadorDeGanho`) e este fator vezes a area, o peso e a zona -- o que o tique de treino paga.
    ///
    /// `GlobalGravGain` (o botao de admin) escala o EXCESSO acima de 1: 1 = a gravidade inteira, 0 = a gravidade nao conta.
    /// ===========================================================================================================
    ///
    /// ============================ A ACLIMATACAO NAO ENTRA AQUI (dono, 2026-10-16) ============================
    /// *"o aclmiation deveria so ter a parte q da um pequeno multiplicador de bp quando vc vai pra uma gravidade abaixo da sua
    /// masterizada, fora isso ele n deveria dar ganho de bp eterno, isso quebra um pouco as coisas"*. No DM a folga da maestria
    /// (`(GravMastered - gravidade) x 0,2`) somava na gravidade do `Grav_Gain`; com a gravidade multiplicando, ela virava um
    /// multiplicador ETERNO de treino (dominar 100x num chao de 1x valia 20,8x). Saiu: a aclimatacao e so o bonus de PODER do
    /// `gravFelt` (`Fighter.Power`, `StatCurves.GravFelt`), que a aba de Formas mostra. DIVERGENCIA DECLARADA.
    /// =======================================================================================================
    ///
    /// (2026-10-28, o pedido 143) LINEAR DE NOVO: de 2026-10-27 22:59 a 2026-10-28 o fator foi `1 + log2(gravidade)` (o pedido 141), e o
    /// dono o desfez -- *"volta a gravidade como era antes"* -- trocando o freio pelo da MAESTRIA (3x mais lenta, ver `GravGain`) e pelo
    /// castigo da gravidade alta (`Esmagamento`, os degraus de 3x e de 5x). (2026-12-07, o pedido 311) A maestria so e 3x mais lenta de 10x
    /// pra cima (abaixo, 10x mais depressa: `MaestriaDepoisDoPasso`), e os degraus nao valem pro novato de jogador num chao de ate 10x
    /// (`Esmagamento.AliviaONovato`).
    /// </summary>
    public double FatorDaGravidade()
    {
        if (GainKnobs.GravidadeNaoMultiplicaDeTeste) return 1;
        double gravidade = Planetgrav + gravmult;
        return 1 + Math.Max(gravidade - 1, 0) * Math.Max(GainKnobs.GlobalGravGain, 0);
    }

    /// <summary>
    /// (2026-10-26) O GANHO DE UMA ATIVIDADE -- treino, meditacao, luta, ki, voo, nado -- entra inteiro no BP e GUARDA uma parte no banco do
    /// potencial (`hiddenpotential`): de 20 a 40% de si, 1,5x isso na classe Prodigial (o dono). Devolve o proprio ganho, pra o chamador
    /// somar no BP. Ver <see cref="GainKnobs.PotencialDoGanhoMin"/>.
    ///
    /// ============================ O PINGO QUE SAIU (e os 20 bilhoes de 2026-10-20) ============================
    /// Ate 2026-10-25 o potencial oculto PINGAVA no BP a cada tique de treino, de meditacao e de soco (`hiddenpotential*BPTick*(1/N)`,
    /// `Train.dm:26-29`, `Meditate.dm:12-15`, `combatgains.dm:156-159`), e o estoque nunca se gastava; o ano ainda somava `BP*Potencial`
    /// nele. Foi por ele que um Majin de 1B com a One Hundred, a One Punch e a One Training ia a 14B numa hora de treino a 500x
    /// (2026-10-20), e por ele que meditar dava um milhao a cada poucos segundos (2026-10-25). No DU o potencial nao pinga: ACUMULA, e so
    /// o Unlock o solta -- e e o que o dono pediu.
    /// ==========================================================================================================
    /// </summary>
    public double GanhoDeAtividade(double ganho) => GanhoDeAtividade(ganho, ativo: true);

    // (2026-12-16, o pedido 417) Receber o premio nao e atividade. O relogio e a reserva do treino ficam intactos.
    public double GanhoDaSaga417(double bruto)
    {
        if (!(bruto > 0) || !double.IsFinite(bruto) || BP >= relBPmax || zoneMasteryMult > 1 || NeoTuffle || tuffle_bp_roubado > 0) return 0;
        if (_treinoDeJogador && LimitarAoTempoDeTreino(1) <= 0) return 0;
        var (guardado, pausa, tempo) = (BPBuffer, Gaintimer, Buffertimer);
        BPBuffer = 0;
        try { return Math.Min(relBPmax - BP, GanhoDeAtividade(CapCheck(bruto), ativo: false)); }
        finally { (BPBuffer, Gaintimer, Buffertimer) = (guardado, pausa, tempo); }
    }

    // (2026-12-16, o pedido 407) Flutuar parado rende o ganho do voo, mas nao preenche o relogio.
    private double GanhoDeAtividade(double ganho, bool ativo)
    {
        if (ganho <= 0) return ganho;
        // (2026-10-29, o pedido 159) O NEO TUFFLE NAO GANHA BP FORA DO HOSPEDEIRO -- o dono: *"Neotuffles n poderiam ganhar bp fora do
        // host"*. No proprio corpo a ficha e a dele (com a marca); dentro de outro corpo a ficha e a COPIA do hospede, sem a marca.
        // (2026-10-31, o pedido 201) E NEM NO HOSPEDEIRO ETERNO: *"vc n consegue treinar nem seu corpo original nem corpos invadidos"* -- a
        // copia que guarda o BP do roubo so cresce pelo dominio, ate o poder que o corpo tinha -- e 110% dele no dominio completo, o
        // adendo 201d (`GameServer.DominarOHospedeiro`).
        if (NeoTuffle || tuffle_bp_roubado > 0) return 0;
        // (2026-12-16, o pedido 407) Guardar nos dois bancos somente o que de fato entrou no BP.
        ganho = AplicarRitmoDeTreino(ganho, ativo);
        if (_treinoDeJogador && ganho > 0 && double.IsFinite(ganho)) bpConquistado417 += ganho;
        if (ganho <= 0) return 0;
        // (2026-10-26) E O BANCO DO ZENKAI, so pra quem tem sangue Saiyajin: de 5 a 15% do mesmo ganho (o DU). Ver `SoltarOZenkai`.
        if (HasZenkai())
            zenkaiGuardado += ganho * (GainKnobs.ZenkaiDoGanhoMin
                                       + GainKnobs.SorteioDoBanco.NextDouble() * (GainKnobs.ZenkaiDoGanhoMax - GainKnobs.ZenkaiDoGanhoMin));
        if (PotencialSemBancoDeTeste) return ganho;
        double fracao = GainKnobs.PotencialDoGanhoMin
                        + GainKnobs.SorteioDoBanco.NextDouble() * (GainKnobs.PotencialDoGanhoMax - GainKnobs.PotencialDoGanhoMin);
        if (string.Equals(Class, "Prodigial", StringComparison.OrdinalIgnoreCase)) fracao *= GainKnobs.BancoDoProdigial;
        hiddenpotential += ganho * fracao;
        return ganho;
    }

    /// <summary>DEFEITO INJETADO (`--ganhoteste`): o ganho nao guarda nada no banco. Lido pela <see cref="GanhoDeAtividade"/>. Falso em jogo, sempre.</summary>
    public static bool PotencialSemBancoDeTeste;


    /// <summary>Ha potencial guardado pra soltar? Menos de 1 de BP nao e nada (um corpo novo nasce com 1).</summary>
    public bool TemPotencialGuardado => hiddenpotential >= 1;

    /// <summary>
    /// A MAESTRIA DE GRAVIDADE: o teto de aclimatacao so sobe encarando gravidade ACIMA dele -- a cada passe de ficha de todo jogador
    /// (`GameServer.Treinar`), treinando ou nao, como no DM (`Gravity.dm:30-33`; ate 2026-10-18 so no passe do treino e da meditacao, e o
    /// peso, que cansa o treino pelo quadrado, a travava). O BP que este metodo pagava (a parcela `gravidade/1500`) saiu em 2026-10-16: a
    /// gravidade agora multiplica o tique, ver <see cref="FatorDaGravidade"/>.
    ///
    /// A maestria segue a gravidade ABSOLUTA, nao a razao. O sistema antigo de tiers zerava o ganho no instante em que a
    /// maestria alcancava a gravidade, o que empurrava todo mundo pra salas muito acima do que o corpo aguentava.
    ///
    /// (2026-12-07, o pedido 311) Abaixo de 10x de maestria o passe vale 10x o de hoje -- ver <see cref="MaestriaDepoisDoPasso"/>.
    /// </summary>
    public void GravGain()
    {
        double gravidade = gravmult + Planetgrav;

        // o teto de aclimatacao so sobe encarando gravidade ACIMA dele -- (2026-10-28, o pedido 146) e para nos 300x
        // (`GainKnobs.MaestriaMaximaDaGravidade`; era o `GravityCap`, 500x, que hoje e so o da maquina e o da curva da aclimatacao). Quem ja
        // passa do teto sem treino (o nativo de um mundo mais pesado, `Birth.AclimatarAoBerco`) nao e podado aqui: so nao sobe mais.
        if (gravidade > GravMastered && GravMastered < GainKnobs.MaestriaMaximaDaGravidade)
        {
            // a maestria de gravidade nao e BP: o ganho de BP ficou 20x menor (2026-10-16) e depois 2x (2026-10-23), ela segue no ritmo do DM
            // -- (2026-10-28, o pedido 143) dividido por `GainKnobs.LentidaoDaMaestria` (3): *"triplique o tempo da maestria"* -- e
            // (2026-12-07, o pedido 311) somado pelo `MaestriaDepoisDoPasso`: abaixo de 10x de maestria esse passo lento vale 10x
            double lento = (0.001 + GainKnobs.BPTickDoDm * 10 * gravidade * GravMod * GainKnobs.GlobalGravGain * 0.02) / GainKnobs.LentidaoDaMaestria;
            GravMastered = MaestriaDepoisDoPasso(lento);
            GravMastered = Math.Min(Math.Min(gravidade, GravMastered), GainKnobs.MaestriaMaximaDaGravidade);
        }
    }

    /// <summary>
    /// (2026-12-07, o pedido 311) O PASSO DA MAESTRIA DE GRAVIDADE, por onde passam os dois ganhos dela: o passe do <see cref="GravGain"/> e
    /// o golpe do <see cref="AttackGain"/>. O dono: *"Faca com q ganho de maestria de gravidade seja bem mais rapido quando for masterizar ate
    /// gravidade 10x, acima de 10x fica a velocidade lenta atual"*. <paramref name="lento"/> e o passo de hoje (a conta do DM dividida pela
    /// `GainKnobs.LentidaoDaMaestria`); com a maestria ABAIXO de `GainKnobs.MaestriaRapidaAte` (10x, estrito) ele vale
    /// `GainKnobs.PressaDaMaestria` (10) vezes, e o pedaco do passo rapido que passaria de 10,0 volta ao lento (dividido pela pressa). De 10x
    /// pra cima e a soma de hoje, bit a bit. Vale pelo NIVEL da maestria, em qualquer gravidade e em qualquer corpo: o passe e so de jogador
    /// (`GameServer.Treinar`), o soco tambem e do NPC. Humano parado em 10x: de 1x a 10x em ~8,1 min (eram ~81). Devolve a maestria somada;
    /// os tetos (a gravidade do chao, os 300x) sao de quem chama.
    /// </summary>
    private double MaestriaDepoisDoPasso(double lento)
    {
        lento *= 1 + PesoCampo417;
        lento *= Treino417;
        if (GravMastered < GainKnobs.MaestriaRapidaAte)
        {
            double rapida = GravMastered + lento * GainKnobs.PressaDaMaestria;
            return rapida <= GainKnobs.MaestriaRapidaAte ? rapida : GainKnobs.MaestriaRapidaAte + (rapida - GainKnobs.MaestriaRapidaAte) / GainKnobs.PressaDaMaestria;
        }
        return GravMastered + lento;
    }

    /// <summary>
    /// QUANTO O TREINO ESTA RENDENDO AGORA, em vezes -- o `bp_gain_mult()` do DM
    /// (`HtmlUI.dm:108-116`), que la existe **so** pra alimentar a linha "BP GAIN" do painel.
    ///
    /// ============================ SEM ESTE NUMERO O SISTEMA NAO EXISTE ============================
    /// Peso, gravidade e Sala do Tempo sao tres multiplicadores invisiveis: eles mudam quanto BP
    /// entra por tique, e BP por tique nao se ve. A queixa que abriu esta camada e literalmente essa
    /// -- "o sistema e invisivel e parece nao existir". Uma linha na tela e o que transforma tres
    /// numeros escondidos numa DECISAO (vale a pena carregar mais peso? vale ir pra Vegeta?).
    /// ==========================================================================================
    ///
    /// A conta e a razao entre o ganho de agora e o de uma sessao neutra (gravidade 1, sem peso,
    /// fora de zona especial) DO MESMO CORPO: `FatorDaGravidade * weight * zona`. Gravidade e LINEAR,
    /// entao 10x de gravidade le 10x -- e desde 2026-10-16 e isso que o tique de treino PAGA (antes a
    /// gravidade so somava uma parcela de `gravidade/1500`, e o painel mentia). E o numero do ESFORCO: o
    /// potencial nao pinga mais no BP (2026-10-26, <see cref="GanhoDeAtividade"/>).
    ///
    /// O VIGOR ENTRA NO NUMERO (dono, 2026-10-21: *"coloque no bp gain no painel esse multiplicador de
    /// vigor, pros jogadores saberem"*). `StamBPGainMod` e 1,25 com o tanque em 62,5% ou mais e 0,5 no
    /// fundo. Em 2026-10-16 ele tinha saido daqui pra o 1x de gravidade nao aparecer como 1,25; o tique
    /// sempre pagou o vigor, e o painel agora mostra o que paga.
    ///
    /// ============================ UMA DIVERGENCIA DELIBERADA DO DM ============================
    /// O `bp_gain_mult()` original **nao inclui o `htc_gain_mult()`**: dentro da Sala do Tempo o
    /// painel do BYOND mostra ~10x (so a gravidade) enquanto o ganho de verdade e 2800x. E um furo do
    /// original, e copia-lo aqui seria construir a camada 2 inteira e continuar sem a unica coisa que
    /// o dono pediu -- ver o multiplicador. O <see cref="zoneGainMult"/> entra na conta.
    /// ======================================================================================
    ///
    /// (2026-10-23) ZERO COM PESO DEMAIS (2026-10-27: ou com a gravidade acima de 4x a maestria, <see cref="GravidadeDemaisPraTreinar"/>):
    /// acima de 8x o limite do corpo o treino nao rende nada (<see cref="PesoDemaisPraTreinar"/>), e o
    /// painel diz o que o tique paga -- o `weight` continua 8 (ele divide o poder), mas o "8x pesos" seria mentira.
    /// </summary>
    public double MultiplicadorDeGanho()
    {
        if (DemaisPraTreinar()) return 0;
        double gmult = FatorDaGravidade();   // o MESMO fator que o tique paga (2026-10-16)

        // O PESO MULTIPLICA O TREINO, e so pra cima: `weight` nasce em 1 e o `WeightTick` ja o
        // prende entre 1 e 8.
        double wmult = weight > 1 ? weight : 1;

        // (2026-12-02, o pedido 281) ...e a IDADE depois do auge, que o `CapCheck` tambem paga (`GanhoDaIdade`).
        return Math.Max(gmult, 0.01) * wmult * Math.Max(zoneGainMult, 0) * Math.Max(StamBPGainMod, 0) * GanhoDaIdade * Treino417;
    }

    /// <summary>
    /// PESO x GRAVIDADE. O peso efetivo e o que se veste MULTIPLICADO pela gravidade local,
    /// comparado com o recorde do proprio corpo. Razao 1 = dobra os ganhos; acima disso
    /// esmaga (o dano e do sistema de combate).
    ///
    /// O teto `weight_cap_hw` e um RECORDE que nunca cai. Antes ele acompanhava o BP expresso,
    /// e como vestir peso DERRUBA o BP expresso, vestir peso derrubava o proprio teto: espiral
    /// de esmagamento. A semente desfaz o efeito do proprio peso pra nao se morder.
    /// </summary>
    public void WeightTick()
    {
        weight_cap_hw = Math.Max(weight_cap_hw, expressedBP * Math.Max(weight * BPrestriction, 1) * Ephysoff * 20);

        if (Weighted > 0)
        {
            weight_ratio = Weighted * Math.Max(Planetgrav + gravmult, 1) / Math.Max(weight_cap_hw, 1);
            weight = Math.Max(Math.Min(weight_ratio * 2, GainKnobs.WeightGainMax), 1);
            BPrestriction = weight;
        }
        else
        {
            weight = 1;
            weight_ratio = 0;
            BPrestriction = 1;
        }
    }

    /// <summary>
    /// PESO DEMAIS PRA TREINAR? A razao do peso acima de <see cref="GainKnobs.RazaoQueImpedeOTreino"/> (8x o limite do corpo) -- e ai nada
    /// do treino rende: nem o T, nem a meditacao, nem a luta, nem o ki (o BP, o potencial oculto, o Ki, o folego maximo e a maestria de
    /// gravidade da luta; a do chao continua a cada passe, <see cref="GravGain"/>). O dono (2026-10-23): *"usar pesos acima de 8x seu
    /// limite corporal, vc nem conseguiria treinar assim"*. O servidor recusa (ou derruba) o treino e a meditacao com o aviso
    /// (`TreinoEMeditacao.PorQueNao`), e o painel diz 0x (<see cref="MultiplicadorDeGanho"/>).
    ///
    /// O `weight` NAO zera: ele continua dividindo o poder (`deBuff`), cobrando o vigor do treino e freando o passo -- o resto do peso
    /// fica como era, e o esmagamento tambem (a 8x o corpo ja esta preso no chao). E E SO O PESO: o `weight_ratio` leva a gravidade, mas
    /// so existe com peso vestido; gravidade alta sem peso nenhum continua sendo treino (e castigo). Metodo, e nao propriedade: a ficha
    /// vai inteira pro save, e uma propriedade publica entraria nele.
    /// </summary>
    public bool PesoDemaisPraTreinar() => weight_ratio > GainKnobs.RazaoQueImpedeOTreino && !GainKnobs.PesoDemaisTreinaDeTeste;

    /// <summary>
    /// (2026-10-27) GRAVIDADE DEMAIS PRA TREINAR? A gravidade que o corpo sente acima de <see cref="GainKnobs.RazaoDaGravidadeQueImpedeOTreino"/>
    /// (4x a maestria) -- e ai nada do treino rende, como no peso (<see cref="PesoDemaisPraTreinar"/>): o pedido 117 do dono, *"faça com q a
    /// gravidade assim como o peso, se ela for mt acima da sua maestria (4x) vc n consegue nem treinar nela"*. So a gravidade -- a razao do
    /// `Esmagamento.Razao` sem o peso, que tem a regra dele. A maestria do chao continua subindo a cada passe (<see cref="GravGain"/>), e e
    /// ela que tira o corpo dali.
    /// </summary>
    public bool GravidadeDemaisPraTreinar() =>
        Esmagamento.Gravidade(this) / Math.Max(GravMastered, 1) > GainKnobs.RazaoDaGravidadeQueImpedeOTreino;

    /// <summary>
    /// (2026-10-27) O TREINO NAO RENDE NADA: o peso (<see cref="PesoDemaisPraTreinar"/>) ou a gravidade (<see cref="GravidadeDemaisPraTreinar"/>)
    /// passaram do que o corpo aguenta treinar. A pergunta do T, da meditacao, da luta, do ki e do painel.
    /// </summary>
    public bool DemaisPraTreinar() => PesoDemaisPraTreinar() || GravidadeDemaisPraTreinar();

    // =====================================================================
    // O ACUMULADOR DE QUEM NAO ESTA TREINANDO
    // =====================================================================
    /// <summary>
    /// Enquanto o personagem NAO ganha BP (esta interpretando, conversando, parado), um
    /// acumulador enche devagar. No proximo treino ele entra de uma vez. E o que impede que
    /// jogar de roleplay signifique ficar permanentemente pra tras.
    ///
    /// O `Gaintimer` e o inverso: toda vez que o CapCheck paga alguma coisa ele volta pra 50,
    /// e so quando zera o acumulador volta a encher.
    /// </summary>
    public void BufferTick()
    {
        if (Gaintimer == 0 || minuteshot)
        {
            if (Buffertimer <= 3000)
            {
                Buffertimer++;
                BPBuffer += BpGainBase() * GainKnobs.BPTick * Egains * (1.0 / 35);
                if (BPBuffer > relBPmax) BPBuffer = relBPmax;
            }
        }
        else Gaintimer--;
    }

    // =====================================================================
    // LUTAR COM ALGUEM MAIS FORTE
    // =====================================================================
    /// <summary>
    /// Encarar quem e mais forte multiplica o ganho pelo GAP de poder, com teto de 2x -- (2026-12-07, o pedido 309) so com o PODER INTEIRO
    /// (`PoderEmUso.ComOPoderInteiro`: de pe, sem sumir e com a barra em 90% ou mais), e o gap e o do inimigo sobre o 100% de quem ganha
    /// (`PoderEmUso.SemABarra`), e nao sobre o que a barra deixa passar. O dono: *"2x bonus seria somente quando o inimigo e mais forte q o seu
    /// 100% e vc esta em 100%"* -- e *"Deixa ate 90% contar so por precaucao"*. Fora disso o gap e 1, mesmo contra quem e mais forte que o seu
    /// 100%: quem segura o poder fica so com a perda da barra (`PoderEmUso.FatorDaTroca`, no servidor). O bonus do MESTRE e o piso do COLEGA
    /// (abaixo) nao pedem nada disso. Contra o proprio mestre o teto sobe pra 3x e a escala usa o BP BASE -- o poder expresso e
    /// distorcido por forma, raiva, supressao e Ki, e "mestre 3x mais forte = 3x de ganho" so
    /// e estavel comparando o poder de verdade.
    ///
    /// Nunca reduz: oponente igual ou mais fraco da 1x -- menos o MESTRE, que rende no minimo
    /// <see cref="GainKnobs.MasterGainMin"/> enquanto o aluno nao o SUPERAR em BP base (regras do dono, 2026-10-13 e
    /// 2026-10-16; no DM, abaixo de 1,2x de gap o bonus do mestre valia 1). Quem superou fica so com o gap geral.
    ///
    /// (2026-12-07, o pedido 308) O "NUNCA REDUZ" E DESTA FUNCAO: a QUEDA contra o inimigo muito mais fraco (abaixo de 90% do poder expresso de
    /// quem ganha, ate o piso de 10%) mora no `PoderEmUso.FatorDoInimigoFraco`, que o servidor multiplica no `GameServer.FatorDaLuta`.
    ///
    /// (2026-10-13) E CONTRA UM COLEGA -- outro aluno do mesmo mestre -- o ganho nunca e menor que
    /// <see cref="GainKnobs.ColegaDeMestreGain"/>: *"alunos treinando com alunos tb deveriam ganhar um bonus de ganho
    /// mas menor do q treinar com o mestre"*. Fixo, e nao pelo gap: ver a constante.
    /// </summary>
    public double FightGainMult(Fighter? outro, bool ehMeuMestre = false, bool ehColegaDeMestre = false)
    {
        if (outro == null || ReferenceEquals(outro, this)) return 1;

        // CONTRA BICHO NAO HA GAP A EXPLORAR (2026-10-10): socar um leao rende o que socar o ar rende.
        // Ver `Npc.Animais.SemBonusDeLuta`.
        if (Npc.Animais.SemBonusDeLuta(Race, outro.Race)) return 1;

        // (2026-12-07, o pedido 309) O GAP SO COM O PODER INTEIRO (`PoderEmUso.ComOPoderInteiro`: de pe, sem sumir, a barra em 90% ou mais), e
        // sobre o 100% de quem ganha (`PoderEmUso.SemABarra`): a barra em 90% contra um igual nao vira 1,11x. Fora dele, 1 -- e o mestre e o
        // colega abaixo continuam com o piso deles.
        double meu = Math.Max(PoderEmUso.SemABarra(this), 1);
        double dele = Math.Max(outro.expressedBP, 1);
        double geral = PoderEmUso.ComOPoderInteiro(this) ? Math.Min(Math.Max(dele / meu, 1), GainKnobs.FightGainCap) : 1;

        if (ehColegaDeMestre && !ehMeuMestre && !GainKnobs.ColegaSemBonusDeTeste)
            return Math.Max(geral, GainKnobs.ColegaDeMestreGain);
        if (!ehMeuMestre) return geral;

        // LINEAR PELA RAZAO DOS BPs BASE, entre o piso e o teto (`combatgains.dm:97-98`).
        double r = Math.Max(outro.BP, 1) / Math.Max(BP, 1);

        // (2026-10-16) QUEM SUPEROU O MESTRE NAO TEM MAIS O BONUS DELE -- regra do dono: *"se um aluno superar o mestre ele n
        // ganha mais o bonus de bp so ganhando a troca"*. Superar e passar dele em BP BASE, a mesma regua do bonus; fica o gap
        // geral, que contra um mestre mais fraco vale 1x (e a troca PvP por cima, no servidor). O lado do mestre nao muda: o
        // bonus nunca foi de quem ensina.
        if (r < 1 && !GainKnobs.AlunoQueSuperouComBonusDeTeste) return geral;
        double piso = GainKnobs.MestreSemPisoDeTeste ? 1 : GainKnobs.MasterGainMin;
        double bonus = Math.Clamp(r, piso, GainKnobs.MasterGainCap);
        return Math.Max(geral, bonus);   // ter mestre nunca pode PIORAR o ganho
    }

    // =====================================================================
    // ZENKAI
    // =====================================================================
    /// <summary>
    /// Zenkai e exclusivo de DNA Saiyajin -- mais os Bio-Androides tipo Cell, que carregam
    /// celulas Saiyajin. Nenhuma outra raca tem nada disso.
    /// </summary>
    public bool HasZenkai()
    {
        // ============================ AS DUAS GRAFIAS, E ELA E O MOTIVO DE ESTE RAMO SER MUDO ============================
        // O DM chama a raca de `"Bio-Android"` (`combatgains.dm:14`) e o `races.json` deste port a
        // gravou como `"BioAndroid"`, sem hifen -- a mesma dobra que ja existe em Icer/Frost Demon,
        // Kanassa/Kanassa-Jin e SpiritDoll/Spirit Doll. Esta linha testava SO a grafia do DM, entao
        // ela nunca casou com ninguem: era um ramo escrito e inalcancavel.
        //
        // Hoje ele nao tem vitima (a raca nao existia em jogo). No dia em que o tanque abrir, o
        // Zenkai simplesmente NAO viria e ninguem saberia por que -- que e exatamente como os outros
        // seis dados extraidos-sem-consumidor deste port passaram meses sem serem notados.
        //
        // `BioAndroids.EhBio` E NAO DOIS LITERAIS: o predicado mora ao lado da lista de corpos, e
        // `GameServer.Sigilo.cs` e o `skilltrees.json` ja fazem a mesma pergunta em outros dois
        // lugares. Uma copia a mais e mais um lugar pra divergir.
        // =============================================================================================================
        // (v0.3.0) E O ZENKAI DO BIO VEM DO SANGUE, nao da raca: o dono (2026-10-15) -- *"zenkai se tiver saiyajin"*, e
        // *"bio androide sozinho N tem nada"*. Ver `Races.SangueDoBio`. O ramo acima continua sendo o porque de a grafia
        // importar: e ele que reconhece o bio.
        if (Races.BioAndroids.EhBio(Race) || Races.BioAndroids.EhBio(ParentRace))
            return Races.SangueDoBio.BioComOsPassivosDeAntesDeTeste || Races.SangueDoBio.TemSaiyajin(this);
        if (Race == "Saiyan" || ParentRace == "Saiyan") return true;
        if (Race == "Halfbreed" || Race == "Half-Saiyan" || ParentRace == "Half-Saiyan") return true;
        if (canSSJ) return true;
        if (SaiyanLineage.Length > 0) return true;
        return Genoma != null && Genoma.RacePercent("Saiyan") >= 25;
    }

    /// <summary>BP alem do qual o corpo nao arranca mais forca das derrotas.</summary>
    public double ZenkaiCeiling() => ssj3LearnReq > 0 ? ssj3LearnReq : ssj3at * GainKnobs.ZenkaiCapSSJ3Mid;

    /// <summary>
    /// O ZENKAI DESTE CORPO NAO SE APOSENTA. So a classe Kaio -- o corpo Saiyajin que o Kaioshin toma pelo desejo das esferas
    /// (`GameServer.Desejos.VestirCorpoSaiyajin`; no DM, `combatgains.dm:36`, o `Class != "Kaio"`). (2026-10-24) O dono: *"o unico q n
    /// deveria ter cap de zenkai é o kaioshin q roubou corpo de saiyajin pelas esferas"* -- o Legendary e todo o resto tem o teto.
    /// </summary>
    public bool ZenkaiSemTeto => Class == Forms.Catalogo.ClasseRose && !KaioSeAposentaDeTeste;

    /// <summary>
    /// (2026-10-24) QUANTO DO TETO DO ZENKAI SOBRA NESTE BP: 1 no BP zero, 0 no requisito pessoal do SSJ3, em linha reta entre os
    /// dois -- o dono: *"faca o zenkai tb ir perdendo forca ... lentamente ao se aproximar do requisito do ssj3, ate zerar"* ("linha reta
    /// desde o zero"). Desde 2026-10-26 ele pesa o que o banco solta (`SoltarOZenkai`): o dono quis o limite "no req do ssj3 como e
    /// hoje". Sem requisito (0, quem chama sem saber), 1.
    /// </summary>
    public static double FatorDoTetoDoZenkai(double bp, double requisitoDoSsj3) =>
        requisitoDoSsj3 <= 0 ? 1 : Math.Clamp(1 - bp / requisitoDoSsj3, 0, 1);

    /// <summary>
    /// DEFEITO INJETADO (bancada `--desejoteste`): a classe Kaio se aposenta no teto como todo Saiyajin -- o jogo de antes de
    /// 2026-10-24. Lido pelo <see cref="ZenkaiSemTeto"/>. Falso em jogo, sempre.
    /// </summary>
    public static bool KaioSeAposentaDeTeste;

    /// <summary>
    /// (2026-10-26) O BANCO DO ZENKAI -- o `unusedZenkai` do DU (`Train New 2021.dm:2`). Enche com uma fatia de cada ganho de atividade de
    /// quem tem sangue Saiyajin (<see cref="GanhoDeAtividade"/>) e so sai pelo nocaute (<see cref="SoltarOZenkai"/>). Vai pro disco.
    /// </summary>
    public double zenkaiGuardado;

    /// <summary>
    /// (2026-10-26) O ZENKAI, COMO O DONO O MISTUROU COM O DU: todo nocaute solta de 20 a 80% do banco do Zenkai (sem recarga), e o que
    /// sai fica PRA SEMPRE no BP base. O dono, nas perguntas: *"mistura, so saiyajin teria, e o limite dele é no req do ssj3 como é hoje,
    /// e saiyajin kaio n tem limite"*, *"oq sair do banco fica pra sempre"*, *"todo nocaute sem recarga"* e *"se a maioria do corpo do
    /// saiyajin estiver em estado crtico, ele ganha o boost igual da morte (2x) sem precisar morrer"*.
    ///
    ///   * QUEM TEM: o sangue Saiyajin (<see cref="HasZenkai"/>). Sem ele o banco nem enche.
    ///   * O DOBRO: <paramref name="morreuAgora"/> (o `Zenkai(2)` da morte do DU) ou <paramref name="maioriaCritica"/>.
    ///   * QUEM JA ESTAVA MORTO NAO GANHA: o torneio do Ceu nao vira fazenda de BP (`combatgains.dm:28-33`) -- a morte em si conta (e o
    ///     que da o dobro), o nocaute de uma alma, nao.
    ///   * O TETO: o requisito pessoal do SSJ3 (<paramref name="requisitoDoSsj3"/>; sem ele, <see cref="ZenkaiCeiling"/>): o que sai
    ///     mingua em linha reta ate ele (<see cref="FatorDoTetoDoZenkai"/>) e o BP nunca passa dele -- la o Zenkai se aposenta e o banco
    ///     fica. A classe Kaio nao tem teto (<see cref="ZenkaiSemTeto"/>).
    ///
    /// Devolve o BP ganho (0 = nada). Ate 2026-10-25 o Zenkai era pago na hora, pelo poder de quem venceu (10%, ou 15% com o corpo em
    /// farrapos, ate 2x/3x o BP), com recarga de 2,5 h por "x" -- o sistema que este substituiu.
    /// </summary>
    public double SoltarOZenkai(bool morreuAgora, bool maioriaCritica, double requisitoDoSsj3)
    {
        UltimoZenkai = 0;
        if (!HasZenkai() || zenkaiGuardado <= 0) return 0;
        if (dead && !morreuAgora) return 0;
        double teto = ZenkaiSemTeto ? double.PositiveInfinity : requisitoDoSsj3 > 0 ? requisitoDoSsj3 : ZenkaiCeiling();
        double espaco = teto - BP;
        if (espaco <= 0) return 0;

        double sai = zenkaiGuardado * (GainKnobs.ZenkaiSoltaMin
                                       + GainKnobs.SorteioDoBanco.NextDouble() * (GainKnobs.ZenkaiSoltaMax - GainKnobs.ZenkaiSoltaMin));
        zenkaiGuardado -= sai;
        double fator = ZenkaiSemTeto ? 1 : FatorDoTetoDoZenkai(BP, requisitoDoSsj3);
        UltimoZenkai = Math.Min(sai * (morreuAgora || maioriaCritica ? GainKnobs.ZenkaiDobrado : 1) * fator, espaco);
        BP += UltimoZenkai;
        return UltimoZenkai;
    }

    /// <summary>O BP que o ultimo <see cref="SoltarOZenkai"/> deu (0 = nada) -- o servidor o le pro log.</summary>
    public double UltimoZenkai;
}

/// <summary>
/// (2026-12-10, o pedido 364) O AQUECIMENTO DO SELF TRAIN -- o dono: *"uns jogadores comentaram q self train antes de um combate sparing faz
/// eles ganharam um pouco mais no spar por um tempo ... eles gostaram disso entao vamos transformar em um sistema real"*.
///
/// O QUE ELES SENTIAM era o acumulador escondido do DM (`tmp_activ_gains`, um `tmp` do BYOND que aqui ia pro save): o passe de T e o tiro
/// com o `missedtrain` acima de zero o enchiam (o `dir` nunca e escrito neste port, entao o `missedtrain` nao voltava a zero), e o golpe
/// seguinte pagava ate 25x, gastando 25 por golpe. Ele saiu das tres contas (`TrainGain`, `AttackGain`, `BlastGain`).
///
/// O SISTEMA DE VERDADE: o passe de T pago de um JOGADOR enche a <see cref="Fighter.aquecimento"/> (de 0 a 1, em
/// <see cref="GainKnobs.SegundosPraAquecer"/> s); cheia, o jogador le o aviso amarelo (`Fala.AvisoDeAquecimento`, a <see cref="Frase"/>);
/// a primeira troca de golpes depois disso (`GameServer.FatorDaLuta`, contra NPC ou entre jogadores) a gasta e arma o aquecido por
/// <see cref="GainKnobs.SegundosAquecido"/> s (<see cref="Fighter.aquecidoAte"/>), e enquanto ele vale a luta rende
/// <see cref="GainKnobs.GanhoAquecido"/> vezes -- o golpe dado, o levado e as reservas da luta. Meditar e ficar parado nao enchem.
/// </summary>
public static class AquecimentoDoTreino
{
    // (2026-12-15, o pedido 390) O prazo ativo tem prioridade mesmo se a proxima barra ja encheu.
    // Arredondar para cima deixa o ultimo segundo visivel ate acabar o bonus.
    public static int SegundosNaTela(Fighter f, long agoraMs)
    {
        if (f.aquecidoAte > agoraMs) return (int)Math.Ceiling((f.aquecidoAte - agoraMs) / 1000.0);
        return f.aquecimento >= 1 ? (int)GainKnobs.SegundosAquecido : 0;
    }

    /// <summary>
    /// UM PASSE DE T PAGO (o `GameServer.Treinar`, a 5 Hz): soma `segundos` a barra. Devolve sim so no passe que a ENCHE -- o passe do
    /// aviso; cheia, ela nao soma mais nada ate uma troca a gastar.
    /// </summary>
    public static bool Encher(Fighter f, double segundos)
    {
        if (f.aquecimento >= 1) return false;
        f.aquecimento = Math.Min(1, f.aquecimento + segundos / GainKnobs.SegundosPraAquecer);
        if (f.aquecimento < 1 - 1e-9) return false;
        f.aquecimento = 1;
        return true;
    }

    /// <summary>
    /// A TROCA DE GOLPES QUE COMECA A LUTA: com a barra cheia e o aquecido de antes ja acabado, gasta a barra e arma o aquecido ate
    /// `agoraMs` mais <see cref="GainKnobs.SegundosAquecido"/> s. Devolve se armou.
    /// </summary>
    public static bool Armar(Fighter f, long agoraMs)
    {
        if (f.aquecimento < 1 || agoraMs < f.aquecidoAte) return false;
        f.aquecidoAte = agoraMs + (long)(GainKnobs.SegundosAquecido * 1000);
        f.aquecimento = 0;
        return true;
    }

    /// <summary>O fator do aquecido na luta: <see cref="GainKnobs.GanhoAquecido"/> ate o prazo, 1 depois dele (e pra quem nunca armou).</summary>
    public static double Fator(Fighter f, long agoraMs) => agoraMs < f.aquecidoAte ? GainKnobs.GanhoAquecido : 1;

    /// <summary>O AVISO DA BARRA CHEIA, com os numeros de agora (o ingles mora no `lingua-en.json`).</summary>
    public static string Frase()
    {
        double porcento = (GainKnobs.GanhoAquecido - 1) * 100, minutos = GainKnobs.SegundosAquecido / 60;
        return $"você está aquecido! No próximo combate, os seus ganhos rendem {porcento:0}% a mais por {minutos:0.#} minutos.";
    }
}
