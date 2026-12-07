namespace Jandirus.Core.Appearance;

/// <summary>
/// (2026-12-05, o pedido 286) AS FOLHAS DE CORPO QUE SOCAM (`attack`) E ATIRAM (`blast`) COM O TRONCO DE FRENTE PRA CAMERA quando
/// viradas pro LADO. O corpo-base de quase toda raca (`NewPaleMale` e irmas) desenha o `attack_east` com o peito virado pra camera e o
/// parado `walk_east` de perfil; a roupa sem desenho de soco emprestava o parado de PERFIL e ficava "virada pro lado errado" em cima do
/// peito de frente (o dono, com a foto: *"ao usar um soco ou ataque de ki enquanto ta de lado, a roupa n acompanha a mudanca de
/// posicao"*). Quem le e o `CharacterVisual.Escolher`, pelo `VisualCatalog.SocoDeFrente`/`TiroDeFrente`: nestes corpos a roupa sem soco
/// proprio empresta o parado DE FRENTE. Folha fora da lista = o jogo de antes.
///
/// E DADO MEDIDO FORA DO JOGO, e nao pixel lido em jogo (seria engasgo de primeiro uso): o `pedido/286/mede_socos_286.py` do rascunho
/// mede cada folha que vira corpo (a metade de baixo do quadro 0 da pose parece mais com o parado de frente do que com o de lado, com
/// 3 px de deslize) e o `gera_corpos_de_frente.py` escreve este arquivo -- NAO EDITAR A MAO: medir de novo. O robo `--diagsocodelado`
/// refaz a mesma conta no jogo (reguas 4a e 4b) e reprova a lista que envelhecer (folha nova de corpo, arte trocada).
///
/// AQUI E NAO NO `visual.json` porque aquele arquivo e reescrito inteiro pelo extrator (`DmAppearanceScanner.Escrever`): uma lista
/// escrita a mao la sumiria na proxima extracao (o mesmo motivo do `VisualCatalog.Capas`).
/// </summary>
public static class CorposDeFrente
{
    /// <summary>Socam E atiram de frente (105 folhas).</summary>
    private static readonly string[] NosDois =
    [
        "res://Assets/Sprites/Character Icons/Aliens/Alien 10.tres",
        "res://Assets/Sprites/Character Icons/Aliens/Alien 4.tres",
        "res://Assets/Sprites/Character Icons/Aliens/Alien 6.tres",
        "res://Assets/Sprites/Character Icons/Aliens/Alien 8.tres",
        "res://Assets/Sprites/Character Icons/Aliens/Alien 9.tres",
        "res://Assets/Sprites/Character Icons/Aliens/Alien, Burter.tres",
        "res://Assets/Sprites/Character Icons/Aliens/Alien, Guldo.tres",
        "res://Assets/Sprites/Character Icons/Aliens/Bio Experiment.tres",
        "res://Assets/Sprites/Character Icons/Aliens/BuffFrog.tres",
        "res://Assets/Sprites/Character Icons/Aliens/CavemanAlien.tres",
        "res://Assets/Sprites/Character Icons/Aliens/Hatchiyack.tres",
        "res://Assets/Sprites/Character Icons/Aliens/Konatsu.tres",
        "res://Assets/Sprites/Character Icons/Aliens/Race Ginyu.tres",
        "res://Assets/Sprites/Character Icons/Aliens/Race Kui.tres",
        "res://Assets/Sprites/Character Icons/Aliens/Zora.tres",
        "res://Assets/Sprites/Character Icons/Android 18 Base.tres",
        "res://Assets/Sprites/Character Icons/BaseBlackFemale.tres",
        "res://Assets/Sprites/Character Icons/BaseBlackMale.tres",
        "res://Assets/Sprites/Character Icons/BaseTanFemale.tres",
        "res://Assets/Sprites/Character Icons/BaseTanMale.tres",
        "res://Assets/Sprites/Character Icons/BaseWhiteFemale.tres",
        "res://Assets/Sprites/Character Icons/BaseWhiteMale.tres",
        "res://Assets/Sprites/Character Icons/Beerus (God of Destruction).tres",
        "res://Assets/Sprites/Character Icons/Bioandroids/Bio Android 1.tres",
        "res://Assets/Sprites/Character Icons/Bioandroids/Bio Android 2.tres",
        "res://Assets/Sprites/Character Icons/Bioandroids/Bio Android 3.tres",
        "res://Assets/Sprites/Character Icons/Bioandroids/Bio Android 6.tres",
        "res://Assets/Sprites/Character Icons/Black Male.tres",
        "res://Assets/Sprites/Character Icons/Demons/Base_Skully.tres",
        "res://Assets/Sprites/Character Icons/Demons/Demon1.tres",
        "res://Assets/Sprites/Character Icons/Demons/Demon2.tres",
        "res://Assets/Sprites/Character Icons/Demons/Demon4.tres",
        "res://Assets/Sprites/Character Icons/Demons/Satan.tres",
        "res://Assets/Sprites/Character Icons/El Hermano.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/BaseCooler.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling 1 Large.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Form 3.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Form 4 Orange.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Form 4.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Frieza 100% 2.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Frieza 2.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Frieza Form 2, 2.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Frieza Form 2.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Frieza Form 3, 2.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Frieza Form 3.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Frieza Form 4, 2.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Frieza Form 4, 3.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Frieza Form 4.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Frieza.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Full Power.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Kold 2.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Kold Form 2.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Kold.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Koola 2.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Koola Expand 2.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Koola Expand.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Koola Form 2.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Koola Form 3, 2.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Koola Form 3.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Koola Form 4, 3.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Koola.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling Kuriza.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changeling.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Cooler Form 4.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Frostdemon Form 3.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Frostdemon Form 4.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Frostdemon Kold.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Frostdemon Koola.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Frostdemon.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Koola Final Form.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Mecha Frieza.tres",
        "res://Assets/Sprites/Character Icons/Immecka.tres",
        "res://Assets/Sprites/Character Icons/Jiren.tres",
        "res://Assets/Sprites/Character Icons/Kanassan.tres",
        "res://Assets/Sprites/Character Icons/Majins/Female Majin.tres",
        "res://Assets/Sprites/Character Icons/Majins/Majin.tres",
        "res://Assets/Sprites/Character Icons/Majins/Majin1.tres",
        "res://Assets/Sprites/Character Icons/Majins/female majin base (small).tres",
        "res://Assets/Sprites/Character Icons/Makyojin.tres",
        "res://Assets/Sprites/Character Icons/MetaF.tres",
        "res://Assets/Sprites/Character Icons/MetaM.tres",
        "res://Assets/Sprites/Character Icons/Metamori.tres",
        "res://Assets/Sprites/Character Icons/Namekians/Albino Namek.tres",
        "res://Assets/Sprites/Character Icons/Namekians/Namek Young.tres",
        "res://Assets/Sprites/Character Icons/Namekians/NamekOld - Guru Style.tres",
        "res://Assets/Sprites/Character Icons/NewBlackFemale.tres",
        "res://Assets/Sprites/Character Icons/NewBlackMale.tres",
        "res://Assets/Sprites/Character Icons/NewPaleFemale.tres",
        "res://Assets/Sprites/Character Icons/NewPaleMale.tres",
        "res://Assets/Sprites/Character Icons/NewTanFemale.tres",
        "res://Assets/Sprites/Character Icons/NewTanMale.tres",
        "res://Assets/Sprites/Character Icons/Spirit Doll.tres",
        "res://Assets/Sprites/Character Icons/Tan Male.tres",
        "res://Assets/Sprites/Character Icons/Whis.tres",
        "res://Assets/Sprites/Character Icons/White Male.tres",
        "res://Assets/Sprites/Character Icons/Whitefemale.tres",
        "res://Assets/Sprites/Character Icons/Yukenojin.tres",
        "res://Assets/Sprites/Character Icons/spacepirate.tres",
        "res://Assets/Sprites/Clothes/SSj4_Body.tres",
        "res://Assets/Sprites/DU/Mobs/Baby Boy.tres",
        "res://Assets/Sprites/DU/Mobs/Baby Girl.tres",
        "res://Assets/Sprites/DU/Mobs/Black Male Muscular 3.tres",
        "res://Assets/Sprites/DU/Mobs/Kid Buu.tres",
        "res://Assets/Sprites/DU/Mobs/Tan Male Muscular 3.tres",
        "res://Assets/Sprites/DU/Mobs/White Male Muscular 2.tres",
    ];

    /// <summary>So o SOCO e de frente; o tiro sai de lado (2).</summary>
    private static readonly string[] SoNoSoco =
    [
        "res://Assets/Sprites/DU/Mobs/NPC Sheep.tres",
        "res://Assets/Sprites/NPCs/GochekAndroid.tres",
    ];

    /// <summary>So o TIRO e de frente; o soco sai de lado (5).</summary>
    private static readonly string[] SoNoTiro =
    [
        "res://Assets/Sprites/Character Icons/Frost Demons/Changling - Form 1.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changling - Form 2 Orange.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changling - Form 2.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changling - Form 3 Orange.tres",
        "res://Assets/Sprites/Character Icons/Frost Demons/Changling - Form 3.tres",
    ];

    /// <summary>As folhas de corpo que SOCAM de frente (107).</summary>
    public static readonly IReadOnlySet<string> NoSoco = new HashSet<string>([.. NosDois, .. SoNoSoco], StringComparer.Ordinal);

    /// <summary>As folhas de corpo que ATIRAM de frente (110).</summary>
    public static readonly IReadOnlySet<string> NoTiro = new HashSet<string>([.. NosDois, .. SoNoTiro], StringComparer.Ordinal);
}
