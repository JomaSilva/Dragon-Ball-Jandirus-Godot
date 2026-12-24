namespace Jandirus.Core.Races;

// (2026-12-20, o pedido 466) O servidor e a previa consultam o mesmo catalogo. O alfa do PNG indica a posicao na lista.
// As cores iniciais servem ao seletor. Sem escolha a regiao continua com os tons originais da folha.
public static class PaletaFrost466
{
	private sealed record Modelo(string Fonte, params (string Nome, string Cor)[] Regioes);
	private static readonly Dictionary<string, Modelo> Modelos = new(StringComparer.Ordinal)
	{
		["Changeling Frieza 2"] = new("Changeling Frieza 2", ("Armadura", "E0E0E0"), ("Placas", "800080"), ("Pele", "D5869A"), ("Detalhes", "FFCC33")),
		["Changling - Form 2"] = new("Changling - Form 2", ("Armadura", "F5F5F5"), ("Placas", "800080"), ("Pele", "D69696"), ("Marcas", "CFB8CF"),
			("Detalhes", "C6896C"), ("Cristais", "FFCC00")),
		["Frostdemon Form 3"] = new("Frostdemon Form 3", ("Corpo", "E0E0E0"), ("Placas", "800080"), ("Pele", "BD9DBC"), ("Marcas", "990000")),
		["Frostdemon Form 4"] = new("Frostdemon Form 4", ("Corpo", "FFFFFF"), ("Placas", "800080")),
		["Changeling 5 Kold"] = new("Changeling 5 Kold", ("Corpo", "FFFFFF"), ("Placas", "9933FF"), ("Cristais", "000099")),
		["GoldIcer"] = new("GoldIcer", ("Corpo", "FFE64A"), ("Placas", "B261E0")),   // (2026-12-22, o pedido 481) as cores da folha nova
		["BaseCooler"] = new("BaseCooler", ("Armadura", "A8A8A8"), ("Placas", "170486"), ("Pele", "800080")),
		["Changeling 1 Large"] = new("Changeling 1 Large", ("Corpo", "FFFFFF"), ("Placas", "000099"), ("Pele", "330066"), ("Marcas", "CC6600")),
		["Changeling 5 Frieza"] = new("Changeling 5 Frieza", ("Corpo", "FFFFFF"), ("Placas", "663399")),
		["Changeling Form 3"] = new("Frostdemon Form 3", ("Corpo", "E0E0E0"), ("Placas", "800080"), ("Pele", "BD9DBC"), ("Marcas", "990000")),
		["Changeling Form 4 Orange"] = new("Changeling Form 4 Orange", ("Corpo", "FFFFFF"), ("Placas", "FF9900")),
		["Changeling Form 4"] = new("Frostdemon Form 4", ("Corpo", "FFFFFF"), ("Placas", "800080")),
		["Changeling Frieza 100% 2"] = new("Changeling Frieza 100% 2", ("Corpo", "FFFFFF"), ("Placas", "800080")),
		["Changeling Frieza 100% 3"] = new("Changeling Frieza 100% 3", ("Corpo", "FDFEFE"), ("Placas", "810081")),
		["Changeling Frieza 100%"] = new("Changeling Frieza 100%", ("Corpo", "FFFFFF"), ("Placas", "330066")),
		["Changeling Frieza Form 2, 2"] = new("Changeling Frieza Form 2, 2", ("Corpo", "E0E0E0"), ("Placas", "800080"), ("Pele", "BD9DBC"), ("Marcas", "990000")),
		["Changeling Frieza Form 2"] = new("Changeling Frieza Form 2", ("Corpo", "FFFFFF"), ("Placas", "330066"), ("Pele", "FF33FF"), ("Detalhes", "FFFF33")),
		["Changeling Frieza Form 3, 2"] = new("Frostdemon Form 3", ("Corpo", "E0E0E0"), ("Placas", "800080"), ("Pele", "BD9DBC"), ("Marcas", "990000")),
		["Changeling Frieza Form 3"] = new("Changeling Frieza Form 3", ("Corpo", "FFFFFF"), ("Placas", "330066"), ("Pele", "FF33FF"), ("Detalhes", "FFFF33")),
		["Changeling Frieza Form 4, 2"] = new("Changeling Frieza Form 4, 2", ("Corpo", "FFFFFF"), ("Placas", "800080")),
		["Changeling Frieza Form 4, 3"] = new("Changeling Frieza Form 4, 3", ("Corpo", "FFFFFF"), ("Placas", "330066")),
		["Changeling Frieza Form 4"] = new("Changeling Frieza Form 4", ("Corpo", "FFFFFF"), ("Placas", "330066")),
		["Changeling Frieza"] = new("Changeling Frieza", ("Corpo", "FBFCFC"), ("Placas", "330066"), ("Pele", "FF66CC"), ("Detalhes", "FFFF33")),
		["Changeling Full Power"] = new("Changeling Frieza 100% 2", ("Corpo", "FFFFFF"), ("Placas", "800080")),
		["Changeling Kold 2"] = new("Changeling Kold 2", ("Armadura", "E0E0E0"), ("Placas", "386F31"), ("Pele", "A973B7"), ("Detalhes", "86AC99")),
		["Mecha Frieza"] = new("Mecha Frieza", ("Corpo", "FFFFFF"), ("Placas", "800080"), ("Metal", "A8A8A8"), ("Detalhes", "FFBE7D"), ("Cristais", "33FFCC"),
			("Marcas", "333360")),
		["Changeling Kold Form 2"] = new("Changeling Kold Form 2", ("Corpo", "FFFFFF"), ("Placas", "330066"), ("Pele", "CC66FF"), ("Detalhes", "FFFF33"),
			("Marcas", "FF9900")),
		["Changeling Kold"] = new("Changeling Kold", ("Corpo", "FBFCFC"), ("Placas", "330066"), ("Pele", "CC66FF"), ("Detalhes", "FFFF33")),
		["Changeling Koola 2"] = new("Changeling Koola 2", ("Armadura", "E6E6E6"), ("Placas", "5E289D"), ("Pele", "934295"), ("Detalhes", "D53C3C")),
		["Changeling Koola Expand 2"] = new("Changeling Koola Expand 2", ("Corpo", "FCFCFC"), ("Placas", "330066"), ("Cristais", "0000A5")),
		["Changeling Koola Expand"] = new("Changeling Koola Expand", ("Corpo", "FFFFFF"), ("Placas", "330066"), ("Cristais", "0000A5")),
		["Changeling Koola Form 2"] = new("Changeling Koola Form 2", ("Corpo", "FFFFFF"), ("Placas", "000099"), ("Pele", "663399"), ("Marcas", "990000")),
		["Changeling Koola Form 3, 2"] = new("Changeling Koola Form 3, 2", ("Corpo", "FFFFFF"), ("Placas", "170486"), ("Pele", "660066")),
		["Changeling Koola Form 3"] = new("Changeling Koola Form 3", ("Corpo", "FCFCFC"), ("Placas", "330066"), ("Cristais", "0000A5")),
		["Changeling Koola Form 4, 3"] = new("Changeling Koola Form 4, 3", ("Armadura", "EEEEEE"), ("Placas", "0000A5"), ("Pele", "660066")),
		["Changeling Koola Form 4"] = new("Changeling Koola Form 4", ("Corpo", "FFFFFF"), ("Placas", "10008C"), ("Pele", "663399")),
		["Changeling Koola"] = new("Changeling Koola", ("Corpo", "FBFCFC"), ("Placas", "0000A5"), ("Pele", "663399"), ("Marcas", "660000")),
		["Changeling Kuriza"] = new("Changeling Kuriza", ("Corpo", "FBFCFC"), ("Placas", "FF0000"), ("Pele", "FF66CC"), ("Detalhes", "FFFF33"), ("Marcas", "330066")),
		["Changeling"] = new("Changeling Frieza 2", ("Armadura", "E0E0E0"), ("Placas", "800080"), ("Pele", "D5869A"), ("Detalhes", "FFCC33")),
		["Changling - Form 1"] = new("Changling - Form 1", ("Armadura", "F5F5F5"), ("Placas", "9935CC"), ("Pele", "D69696"), ("Marcas", "CFB8CF"),
			("Detalhes", "C6896C"), ("Cristais", "FFCC00")),
		["Changling - Form 2 Orange"] = new("Changling - Form 2 Orange", ("Armadura", "F5F5F5"), ("Placas", "FF6600"), ("Pele", "D69696"), ("Marcas", "CFB8CF"),
			("Detalhes", "C6896C"), ("Cristais", "FFCC00")),
		["Changling - Form 3 Orange"] = new("Changling - Form 3 Orange", ("Armadura", "F5F5F5"), ("Placas", "FF9900"), ("Pele", "D69696"), ("Marcas", "CFB8CF"),
			("Detalhes", "C6896C"), ("Cristais", "FFCC00")),
		["Changling - Form 3"] = new("Changling - Form 3", ("Armadura", "F5F5F5"), ("Placas", "763AB1"), ("Pele", "D69696"), ("Marcas", "CFB8CF"),
			("Detalhes", "C6896C"), ("Cristais", "FFCC00")),
		["Changling - Form 6 - Orange"] = new("Changling - Form 6 - Orange", ("Corpo", "939393"), ("Placas", "FFAD32")),
		["Changling - Form 6"] = new("Changling - Form 6", ("Corpo", "939393"), ("Placas", "33CCFF")),
		["ChanglingForm7"] = new("ChanglingForm7", ("Armadura", "C4C4C4"), ("Placas", "3333FF"), ("Pele", "AA38C2")),
		["ChanglingMetal"] = new("ChanglingMetal", ("Corpo", "BAD0D6"), ("Placas", "08655E")),
		["Cooler Form 4"] = new("Changeling Koola Form 3, 2", ("Corpo", "FFFFFF"), ("Placas", "170486"), ("Pele", "660066")),
		["Frostdemon Kold"] = new("Changeling Kold 2", ("Armadura", "E0E0E0"), ("Placas", "386F31"), ("Pele", "A973B7"), ("Detalhes", "86AC99")),
		["Frostdemon Koola"] = new("Changeling Koola 2", ("Armadura", "E6E6E6"), ("Placas", "5E289D"), ("Pele", "934295"), ("Detalhes", "D53C3C")),
		["Frostdemon"] = new("Changeling Frieza 2", ("Armadura", "E0E0E0"), ("Placas", "800080"), ("Pele", "D5869A"), ("Detalhes", "FFCC33")),
		["King Kold Form 2 Orange"] = new("King Kold Form 2 Orange", ("Corpo", "FFFFFF"), ("Placas", "FFCC00")),
		["King Kold Form 2"] = new("Changeling 5 Kold", ("Corpo", "FFFFFF"), ("Placas", "9933FF"), ("Cristais", "000099")),
		["Koola Final Form"] = new("Changeling Koola Form 4, 3", ("Armadura", "EEEEEE"), ("Placas", "0000A5"), ("Pele", "660066")),
	};

	public static int Canais(string nome) => !string.IsNullOrEmpty(nome) && Modelos.TryGetValue(nome, out var m) ? m.Regioes.Length : 0;
	public static string Fonte(string nome) => Modelos[nome].Fonte;
	public static string Rotulo(string nome, int canal) => Modelos[nome].Regioes[canal].Nome;
	public static string Cor(string nome, int canal) => Modelos[nome].Regioes[canal].Cor;
}
