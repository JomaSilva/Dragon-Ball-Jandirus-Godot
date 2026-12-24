namespace Jandirus.Core.Stats;

/// <summary>
/// A CADEIA DE STATS -- o `statify()` do BYOND (Modules/Stats/Level/master.dm).
///
/// Tres degraus, sempre nesta ordem:
///
///   cru      physoff, speed, kiskill...   o que o genoma deu e o treino subiu
///     |
///   R<stat>  (cru x Mod + Buff) x Estilo x penalidade de fadiga
///     |
///   E<stat>  StatCap(R) -- a curva de retorno decrescente
///
/// A regra de ouro do sistema (esta escrita em maiusculas no proprio DM): stat 10 ja e
/// ENORME. Por isso o E<stat> satura perto de 10 e e ele, nunca o cru, que entra em dano,
/// esquiva e regeneracao.
///
/// O QUE NAO ENTROU: o statify do BYOND tambem DISPARA coisas (curar, regenerar Ki, drenar
/// folego, checar aura, aplicar gravidade, atualizar o God Ki). Isso e efeito de tick, nao
/// conta de stat, e cada um vem com o seu sistema nas etapas seguintes. Aqui fica so o
/// calculo -- que e justamente o que precisa rodar igual nas duas pontas.
/// </summary>
public sealed partial class Fighter
{
    /// <summary>
    /// O ANO QUE FECHOU: conta em <see cref="anosDesdeACriacao"/> os anos de vida que fecharam NESTA conta, contados da criacao do
    /// personagem (nao e <see cref="Idade"/>: quem nasce aos 18 e faz 19 passa 1). Zero nao conta.
    ///
    /// (2026-10-26) SO CONTA: ate 2026-10-25 o ano tambem somava `BP * Potencial` no potencial oculto (o `AgeCheck` do DM,
    /// `Aging.dm:125-139`). O banco do potencial e o do DU, e o dono mandou tirar o sistema antigo inteiro.
    /// </summary>
    public void ContarOsAnos(int anosVividos)
    {
        if (anosVividos <= 0) return;
        anosDesdeACriacao += anosVividos;
    }

    /// <summary>
    /// (2026-12-23, o pedido 482) O TAMANHO QUE JA MORA NOS `*Mod`: o ajuste da criacao (`CharacterDraft.PorteDoCorpo`) entra neles uma vez, no
    /// nascimento, e vai pro save com eles. Medio em quem ninguem ajustou (o NPC). Quem copia os mods de um corpo pra outro copia este junto.
    /// </summary>
    public Races.Tamanho tamanhoNosMods;

    /// <summary>
    /// (2026-12-23, o pedido 482) O TAMANHO DE AGORA (`Races.Tamanhos.DeAgora`), escrito pelo servidor. Nulo = o dos mods. Diferente dele, a conta
    /// tira um ajuste e poe o outro SEM TOCAR nos mods: sair da forma, ou crescer, devolve os numeros de antes, ponto por ponto.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore] public Races.Tamanho? tamanhoDeAgora;

    /// <summary>
    /// O tamanho de uma ficha gravada antes do 482, lido nos proprios mods: a defesa fisica dividida pela velocidade da 0,5 no Small, 1 no Medium e
    /// 1,86 no Large, e nenhuma skill que mexe nas duas chega perto dos cortes. So onde o save nao guarda a escolha (a copia do Neo Tuffle).
    /// </summary>
    public void ReconhecerOTamanho()
    {
        if (tamanhoNosMods != Races.Tamanho.Medio || !(speedMod > 0)) return;
        tamanhoNosMods = (physdefMod / speedMod) switch { < 0.75 => Races.Tamanho.Pequeno, > 1.4 => Races.Tamanho.Grande, _ => Races.Tamanho.Medio };
    }

    private (double Speed, double KiOff, double PhysOff, double PhysDef, double KiDef, double KiRegen) ModsDoTamanho()
    {
        if (tamanhoDeAgora is not { } agora || agora == tamanhoNosMods) return (speedMod, kioffMod, physoffMod, physdefMod, kidefMod, kiregenMod);
        var tira = Races.CharacterDraft.PorteDoCorpo(Races.Tamanhos.Porte(tamanhoNosMods));
        var poe = Races.CharacterDraft.PorteDoCorpo(Races.Tamanhos.Porte(agora));
        return (speedMod / tira.Speed * poe.Speed, kioffMod / tira.KiOff * poe.KiOff, physoffMod / tira.PhysOff * poe.PhysOff,
                physdefMod / tira.PhysDef * poe.PhysDef,
                // os `*Mod` nascem em 1: o -0,2 do Large vale como fator, e a skill que multiplica depois (o Tsujin) continua inteira
                kidefMod / (tira.KiDef + tira.KiDefSoma) * (poe.KiDef + poe.KiDefSoma),
                kiregenMod - tira.KiRegenSoma + poe.KiRegenSoma);
    }

    /// <summary>
    /// O corpo que nasce com os `*Mod` de outro copiados (o reflexo, o Split Form, a outra metade do Majin, a simulacao) leva o tamanho que mora
    /// neles. A regeneracao de Ki eles nao copiam: ela nasce em 1, com a parte do tamanho.
    /// </summary>
    public void NascerNoTamanho(Races.Tamanho tamanho)
    {
        tamanhoNosMods = tamanho;
        kiregenMod = 1 + Races.CharacterDraft.PorteDoCorpo(Races.Tamanhos.Porte(tamanho)).KiRegenSoma;
    }

    public void Statify()
    {
        if (BP == 0) return;
        var mods = ModsDoTamanho();

        staminapercent = Math.Max(stamina, 1) / maxstamina;

        // ESCALA TROCADA NO ORIGINAL: staminadeBuff e 0-100 (o CheckNutrition escreve ate 100),
        // mas esta linha o trata como 0-1. O resultado pratico e que statstamina fica preso em 1
        // -- so cai com o personagem abaixo de 1% de folego (e cai de verdade desde 2026-10-24, quando o
        // staminadeBuff passou a ser escrito: `Nutricao.FolegoNoPoder`). Portado como esta: mexer aqui
        // mudaria offense/defense de todo mundo de uma vez.
        statstamina = Math.Max(Math.Min(1, staminadeBuff), 0.8);

        // Estaminamod ainda e o do tick ANTERIOR nestas duas linhas (o DM so recalcula ele
        // mais abaixo). Mantido na mesma ordem de proposito.
        if (staminapercent <= 0.05 && !dead) maxstamina += Math.Abs(0.0001 * Estaminamod);
        maxstamina = Math.Min(200 * Math.Abs(Estaminamod), maxstamina);

        if (isconcealed) { concealeddeBuff = 0.5; concealedBuff = 1.5; }
        else { concealeddeBuff = 1; concealedBuff = 1; }

        Ewillpower = Math.Max(TwillpowerMod * willpowerMod, 0.1);
        Estaminamod = staminagainMod * staminadrainStyle * satiationMod * Ewillpower;

        // Quanto o folego mexe no GANHO de BP. No BYOND mora no CheckNutrition (StaminaDrain.dm),
        // mas e funcao pura de folego e o CapCheck depende dele -- fica junto do resto do calculo.
        // Meio tanque = 1x; cheio = 1,25x; vazio = 0,5x. Treinar exausto rende metade.
        StamBPGainMod = DmMath.Clamp(stamina / (maxstamina * 0.5), 0.5, 1.25);

        // --- velocidade -------------------------------------------------
        // `formaSpeed` entra AQUI e nao no `Tspeed` porque o `Tspeed` esta morto nesta linha: ele
        // multiplica `speedBuff`, que nasce em zero. Ver o cabecalho do canal em `Fighter.cs`.
        Rspeed = (Math.Max(speed, 0.1) * Math.Max(mods.Speed, 0.1) + Math.Max(speedBuff * Tspeed, 0.1))
                 * speedStyle * formaSpeed * racialSpeed * DmMath.Clamp(staminapercent * Ewillpower, 0.75, 1);
        Rspeed *= Atributos417;
        Espeed = StatCurves.StatCap(Rspeed);

        if (!IsInFight) speedDIFF = 1;
        dashingMod = dashing ? 1 / (Espeed + 1) : 1;

        // O CUSTO DE ESTAR ESPALHADO EM MAIS DE UM CORPO. Uma copia viva sem maestria vale 0,5 (=
        // metade do poder expresso); cada 0,2 de maestria -- uma subida do `Splitformskill` do
        // `Split Forms.dm` -- devolve um pedaco, e maestria 1 anula o custo de uma copia.
        //
        // QUEM GASTA ESTE NUMERO e o `deBuff` do `PowerLevel`, e SO ELE. Ate 2026-09-02 ele era
        // calculado aqui e jogado fora la, porque no DM entra dentro de um `max(...,1)` que um fator
        // <= 1 nunca atravessa -- ver a divergencia declarada em `Fighter.Power.cs`.
        splitformdeBuff = Math.Min((1 + splitformMastery) / (1 + splitformCount), 1);

        // --- os sete stats ----------------------------------------------
        // Forma canonica: (base x Mod + Buff) x Estilo x fadiga. Quem sofre com fadiga:
        // offense/defense fisico e de ki. Technique, Ki Skill e Esoteric NAO sofrem -- sao
        // conhecimento, nao musculo.
        double fadiga = DmMath.Clamp(statstamina * Ewillpower, 0.6, 1);

        // Os `forma*` sao o canal da FORMA ATIVA (ver `Fighter.cs`): entram como fator do R inteiro,
        // no mesmo posto do `*Style`, e ficam de fora do `powerlevel()` de proposito.
        Rphysoff = (Math.Max(physoff, 0.1) * Math.Max(mods.PhysOff, 0.1) + Math.Max(physoffBuff + Tphysoff, 0.1))
                   * physoffStyle * formaPhysoff * racialPhysoff * fadiga * Math.Max(0.01, phys_remove);
        // A ARMADURA DE TECH soma aqui, junto do `physdefBuff` -- que e onde o `Equip()` do DM a poe
        // (`usr.physdefBuff+=armorincrease`, `Armor.dm:29`). Ela nao e escrita NO `physdefBuff` porque o quanto ela
        // rende cai com o poder (regra do dono): ver `Items.ArmaduraDeTech.Bonus`.
        Rphysdef = (Math.Max(physdef, 0.1) * Math.Max(mods.PhysDef, 0.1)
                    + Math.Max(physdefBuff + Tphysdef + Items.ArmaduraDeTech.Bonus(this), 0.1))
                   * physdefStyle * formaPhysdef * racialPhysdef * fadiga;
        Rtechnique = (Math.Max(technique, 0.1) * Math.Max(techniqueMod, 0.1) + Math.Max(techniqueBuff + Ttechnique, 0.1))
                   * techniqueStyle * formaTecnica * racialTecnica;
        Rkioff = (Math.Max(kioff, 0.1) * Math.Max(mods.KiOff, 0.1) + Math.Max(kioffBuff + Tkioff, 0.1))
                   * kioffStyle * formaKioff * racialKioff * fadiga;
        Rkidef = (Math.Max(kidef, 0.1) * Math.Max(mods.KiDef, 0.1) + Math.Max(kidefBuff + Tkidef, 0.1))
                   * kidefStyle * formaKidef * racialKidef * fadiga;
        Rkiskill = (Math.Max(kiskill, 0.1) * Math.Max(kiskillMod, 0.1) + Math.Max(kiskillBuff + Tkiskill, 0.1))
                   * kiskillStyle * racialKiskill;
        Rmagiskill = (Math.Max(magiskill, 0.1) * Math.Max(magiMod, 0.1) + Math.Max(magiBuff + Tmagi, 0.1))
                   * Tmagimon * magiStyle;
        Rphysoff *= Atributos417;
        Rphysdef *= Atributos417;
        Rtechnique *= Atributos417;
        Rkioff *= Atributos417;
        Rkidef *= Atributos417;
        Rkiskill *= Atributos417;
        Rmagiskill *= Atributos417;

        if (kiarmor > 0 && superkiarmor <= kiarmor * GlobalKiArmorMod) superkiarmor++;
        Esuperkiarmor = DmMath.Clamp(superkiarmor * superkiarmorMod, 0, 100);

        Ephysoff = StatCurves.StatCap(Rphysoff);
        Ephysdef = StatCurves.StatCap(Rphysdef);
        Etechnique = StatCurves.StatCap(Rtechnique);
        Ekioff = StatCurves.StatCap(Rkioff);
        Ekidef = StatCurves.StatCap(Rkidef);
        Ekiskill = StatCurves.StatCap(Rkiskill);
        Emagiskill = StatCurves.StatCap(Rmagiskill);
        // (2026-10-30, o pedido 176) o piso de combate do Bills, DEPOIS do teto -- ver `PisoDeCombate`
        if (PisoDeCombate is { } piso) AplicarOPisoDeCombate(piso);

        Epspeed = Math.Max(Espeed / (speedDIFF * dashingMod), 0);

        // Velocidade de ACAO (quanto tempo cada golpe custa). Duas camadas de log em cima da
        // velocidade e da tecnica, e o resultado preso entre 5 e 22 decimos de segundo.
        // hpratio/kiratio aqui sao os do tick anterior -- o PowerLevel e quem os escreve, e
        // ele roda DEPOIS. No primeiro tick valem 0 e o denominador cai pro piso 1, o que so
        // faz o personagem comecar com a velocidade de acao base.
        double a = DmMath.Pow(DmMath.Log(10.15, Espeed), 2) + 1;
        double b = DmMath.Pow(DmMath.Log(10, Math.Max(Ekiskill / 2, Etechnique / 2.125)), 2) + 1;
        double dentro = Math.Max(a * b * hpratio * kiratio, 0.1);
        double denom = Math.Max(DmMath.Log(10, Math.Max(DmMath.Log(10, dentro) * 3, 1)) * 4, 1);
        Eactspeed = DmMath.Clamp(actspeed / denom, 5, 22);

        UpdateMaxKi();

        // (2026-10-26) SEM O POTENCIAL: ate 2026-10-25 a razao potencial-oculto/BP (o `hdnptlmod` do DM, `master.dm:180-184`) engordava a
        // raiva maxima e o Ki maximo de quem tinha mais potencial que poder (o "modo Uub"), e o Ki nao caia mais quando o BP alcancava.
        // O potencial virou o banco do DU, e o dono tirou o sistema antigo inteiro: guardar potencial nao mexe em Ki nem em raiva.
        //
        // piso 120 pra um baseAnger perdido nao deixar o personagem "Muito Irritado" pra sempre
        // (o bonus da skill Legendary Anger entra AQUI -- `master.dm:180` --, e por isso ela sobe os DOIS degraus da
        // raiva por amigo: os dois saem do `MaxAnger`, ver `Combat.RaivaEmDegraus`. O `? 0` e o defeito injetado da
        // bancada; em jogo ele e sempre falso.)
        MaxAnger = Math.Max(120, Ewillpower * angerMod * baseAnger)
                   + (Jandirus.Core.Combat.RaivaEmDegraus.LegendaryAngerSoNoTetoDeTeste ? 0 : legendaryAngerBonus);
        MaxKi = baseKi * KiMod * kiAmp * trueKiMod * Math.Max(0.01, kicapacity_remove) * TMaxKi * racialMaxKi;

        // (2026-10-18) O TANQUE DO CHEFE DE SAGA TEM PISO -- o dono: *"o freeza n ta usando death beam"*. O Ki sem fim do chefe (o
        // cadeado `Nutricao.KiSempreCheio`) reenchia um tanque de NPC -- 259 no Freeza de Namek --, e o Death Beam cobra `kireq*25` por
        // ciclo (`DeathBeam.dm:46`): 975 desse tanque, quase quatro dele inteiro. A IA nunca o achava pagavel (nem a Death Ball, 279), e
        // o verb o recusaria. Com o piso, o tiro mais caro que um chefe sabe cabe num terco do tanque, e o cadeado o devolve no fim do
        // tique. Ver `PisoDoTanqueDeChefe`.
        if (KiDeChefe && !ChefeSemPisoDeTanqueDeTeste) MaxKi = Math.Max(MaxKi, PisoDoTanqueDeChefe);

        // Capacidade de concentrar Ki no corpo antes de se machucar, e o teto do power-up.
        // O max(...,1) envolve o ARGUMENTO INTEIRO do log: so o fator de skill protegido nao
        // bastava -- um KiMod zerado fazia log(8, 0) derrubar o statify a cada tick.
        // SEM O POTENCIAL (2026-10-22): o teto seguro e das pericias, do Energy Level e do Ki Skill. DIVERGENCIA DECLARADA do DM
        // (`master.dm:182`, que le o `hdnptlmod` dentro do log8).
        double skillKi = Math.Max(kicirculationskill / 10 * (kigatheringskill / 10), 1) * KiMod * Math.Max(Ekiskill, 0.1);
        kicapacity = 1.3 * kicapacityMod
                     * Math.Max(MaxKi * Math.Max(DmMath.Log(8, Math.Max(skillKi, 1)), 1) * OozaruBuff, 1.3 * MaxKi);

        double skillPup = Math.Max(kicirculationskill / 10 * (kicontrolskill / 10), 1)
                          * KiMod * kicapacityMod * Math.Max(Ekiskill, 0.1);
        // ============================ O TETO DO JOGO E 200% (dono, 2026-10-13) ============================
        // *"o teto limite do jogo q vc pode ter de ki seria 200%, entao escale as pericias e skills etc pro teto de
        // 200%, pq atualmente rapidinho vc consegue passar de 200% de ki oq quebra um pouco as coisas no jogo.
        // (entao 200% seria o cara q tem uma pericia absurda, no maximo, do controle de ki)"*.
        //
        // A conta do DM (`master.dm:183`) e `1.4 * log7(circulacao/10 * controle/10 * KiMod * kicapacityMod *
        // hdnptlmod * Ekiskill)`: com as duas pericias em 30 ja passava de 200%, e no talo chegava a 500%. A de
        // agora le SO as duas pericias (`CargaDeKi.TetoPelaPericia`): 140% de fabrica, 200% com as duas no maximo.
        // O botao devolve a de la, pra bancada.
        // ====================================================================================================
        powerupcap = Jandirus.Core.Combat.CargaDeKi.TetoPelaFormulaDoDmDeTeste
            ? Math.Max(1.4 * Math.Max(DmMath.Log(7, Math.Max(skillPup, 1)), 1) * OozaruBuff, 1.4)
            : Jandirus.Core.Combat.CargaDeKi.TetoPelaPericia(kicirculationskill, kicontrolskill);
        // (v0.4.0) O TETO RACIAL DA CARGA: o Immeasurable Potential do meio-Saiyajin leva a mesma escala a 225% -- ver `CargaDeKi.TetoDuro`.
        powerupcap *= Math.Max(racialTetoDaCarga, 0.01);

        // Regeneracao de Ki: sempre passa por Ki Skill e pela MAIOR entre tecnica e esoterico. SEM O POTENCIAL (2026-10-22): no DM o
        // `hdnptlmod` entrava aqui direto e de novo pelo `MaxKi` (`master.dm:184`). DIVERGENCIA DECLARADA.
        KIregen = Ki417 * mods.KiRegen * basekiregen * kiregenStyle * trueKiMod * Tkiregen
                  * Ekiskill * Math.Max(Emagiskill, Etechnique)
                  * (MaxKi / 100) * (statstamina * 5) * concealeddeBuff
                  * DmMath.Log(10, Math.Max(kigatheringskill, 10)) / 900;

        MagicCap = 2000 * Emagiskill * mana_cap_mod;
    }

    /// <summary>
    /// (2026-10-20) A CONTA DE VOLTA DO <see cref="Statify"/>: os oito atributos CRUS que fazem o `R` de cada um sair no ALVO pedido. E o chefe
    /// de saga (e o Bills) com o DOBRO do jogador mais forte -- o dono: *"faça os stats do boss(todos os de saga e contando o bills) ser o dobro
    /// do jogador mais forte"* (ver `GameServer.DarODobroAoChefe`). O `R` e o numero que a aba Stats mostra (vezes 10), e ele e LINEAR no cru:
    /// `R = (max(cru,0.1) x max(Mod,0.1) + soma) x fator`, com a soma (buff + T) e o fator (estilo, forma, racial, fadiga) que o corpo tem
    /// agora -- as oito linhas do `R` acima, lidas de tras pra frente. Roda o `Statify` antes (os canais de agora) e depois (o `R` novo).
    ///
    /// QUEM MEXER NAS LINHAS DO `R` ACIMA MEXE AQUI JUNTO: a bancada (`--torneiocellteste`, familia W) confere o `R` dos oito no alvo.
    /// </summary>
    public void FixarAtributos(double physoffR, double physdefR, double techniqueR, double kioffR, double kidefR, double kiskillR,
                               double speedR, double magiR)
    {
        Statify();
        double fadiga = DmMath.Clamp(statstamina * Ewillpower, 0.6, 1);
        var mods = ModsDoTamanho();
        physoff = CruPara(physoffR, mods.PhysOff, Math.Max(physoffBuff + Tphysoff, 0.1),
                          physoffStyle * formaPhysoff * racialPhysoff * fadiga * Math.Max(0.01, phys_remove));
        physdef = CruPara(physdefR, mods.PhysDef, Math.Max(physdefBuff + Tphysdef + Items.ArmaduraDeTech.Bonus(this), 0.1),
                          physdefStyle * formaPhysdef * racialPhysdef * fadiga);
        technique = CruPara(techniqueR, techniqueMod, Math.Max(techniqueBuff + Ttechnique, 0.1), techniqueStyle * formaTecnica * racialTecnica);
        kioff = CruPara(kioffR, mods.KiOff, Math.Max(kioffBuff + Tkioff, 0.1), kioffStyle * formaKioff * racialKioff * fadiga);
        kidef = CruPara(kidefR, mods.KiDef, Math.Max(kidefBuff + Tkidef, 0.1), kidefStyle * formaKidef * racialKidef * fadiga);
        kiskill = CruPara(kiskillR, kiskillMod, Math.Max(kiskillBuff + Tkiskill, 0.1), kiskillStyle * racialKiskill);
        speed = CruPara(speedR, mods.Speed, Math.Max(speedBuff * Tspeed, 0.1),
                        speedStyle * formaSpeed * racialSpeed * DmMath.Clamp(staminapercent * Ewillpower, 0.75, 1));
        magiskill = CruPara(magiR, magiMod, Math.Max(magiBuff + Tmagi, 0.1), Tmagimon * magiStyle);
        Statify();
    }

    /// <summary>O cru que da este `R`: `(R / fator - soma) / max(Mod, 0.1)`, no piso de 0,1 que o `Statify` poe no cru.</summary>
    private static double CruPara(double r, double mod, double soma, double fator) =>
        Math.Max((r / Math.Max(fator, 1e-9) - soma) / Math.Max(mod, 0.1), 0.1);

    /// <summary>
    /// (2026-10-30, o pedido 176) OS STATS DE COMBATE ABAIXO DOS QUAIS ESTE CORPO NAO FICA -- os oito `E` do <see cref="Statify"/>, DEPOIS do teto
    /// suave (`StatCurves.StatCap`). E o Bills, o dono: *"Bills assim como vilões de saga, deveria ter stats acima do jogador mais forte"*.
    ///
    /// O 1,25x que o chefe ganha no atributo cru (<see cref="FixarAtributos"/>, o `R` da aba Stats) quase some no teto: o `E` satura perto de 10
    /// (o pico e em R ~40, e depois ele CAI devagar), entao o Bills ficava so 0-14% acima do mais forte no combate -- e igual a ele acima de R 40.
    /// O piso vale depois do teto, e quem o escreve e o servidor (`GameServer.DarODobroAoChefe`). A aba Stats continua mostrando o `R`. Nulo = sem
    /// piso, que e todo corpo que nao e o Bills. FORA DO SAVE: e do servidor, refeito a cada segundo.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore] public PisoDosStats? PisoDeCombate;

    private void AplicarOPisoDeCombate(PisoDosStats p)
    {
        Ephysoff = Math.Max(Ephysoff, p.Physoff);
        Ephysdef = Math.Max(Ephysdef, p.Physdef);
        Etechnique = Math.Max(Etechnique, p.Technique);
        Ekioff = Math.Max(Ekioff, p.Kioff);
        Ekidef = Math.Max(Ekidef, p.Kidef);
        Ekiskill = Math.Max(Ekiskill, p.Kiskill);
        Espeed = Math.Max(Espeed, p.Speed);
        Emagiskill = Math.Max(Emagiskill, p.Magiskill);
    }

    /// <summary>
    /// (2026-10-30, o pedido 176) O PISO ACIMA DE QUEM JOGA: cada um dos oito stats de combate em <paramref name="vezes"/> o MAIOR entre os
    /// <paramref name="jogadores"/> -- stat por stat, como as pericias do chefe (<see cref="PericiasNoMaximo"/>): o Bills nunca fica abaixo de
    /// ninguem, nem do jogador que tem menos BP e mais defesa. Nulo sem ninguem jogando.
    /// </summary>
    public static PisoDosStats? PisoAcimaDe(IReadOnlyList<Fighter> jogadores, double vezes)
    {
        if (jogadores.Count == 0) return null;
        double M(Func<Fighter, double> ler)
        {
            double m = 0;
            foreach (Fighter j in jogadores) m = Math.Max(m, ler(j));
            return vezes * m;
        }
        return new PisoDosStats(M(f => f.Ephysoff), M(f => f.Ephysdef), M(f => f.Etechnique), M(f => f.Ekioff), M(f => f.Ekidef),
                                M(f => f.Ekiskill), M(f => f.Espeed), M(f => f.Emagiskill));
    }

    /// <summary>Ajuste global de armadura de ki (era `globalkiarmormod`, um knob de admin).</summary>
    public static double GlobalKiArmorMod = 1;

    /// <summary>
    /// Teto do Ki BASE, que cresce com o BP e nao com treino direto. `KiUnlockPercent` (10%)
    /// e o quanto desse teto o personagem realmente destravou.
    /// </summary>
    public void UpdateMaxKi()
    {
        if (BP <= 0) return;
        baseKiMax = DmMath.Round(100 * Math.Max(DmMath.Pow(DmMath.Log(10, BP), 2.3), 1), 1) * KiUnlockPercent;
    }

    /// <summary>Quanto de um ganho de Ki base cabe antes de bater no teto.</summary>
    public double KiCapCheck(double gap)
    {
        double check = baseKiMax - gap;
        return check > 0 ? gap : baseKiMax - baseKi;
    }
}

/// <summary>(2026-10-30, o pedido 176) Os oito stats de combate (`E`) de um piso -- ver <see cref="Fighter.PisoDeCombate"/>.</summary>
public readonly record struct PisoDosStats(double Physoff, double Physdef, double Technique, double Kioff, double Kidef, double Kiskill,
                                           double Speed, double Magiskill);
