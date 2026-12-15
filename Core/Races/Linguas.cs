using System.Text;
using Jandirus.Core.Stats;

namespace Jandirus.Core.Races;

/// <summary>
/// AS LINGUAS DO SAY (2026-10-27) -- os pedidos 118 e 121 do dono: *"no say cada raça tenha sua lingua nativa, e caso um jogador fale com
/// algum jogador q nao entende sua lingua nativa, o jogo vai embaralhar [...] lingua teria tipo uma maestria, indo de 0% entendendo NADA,
/// ate 100% q vc entende tudo, as palavras vao ficando gradualmente menos confusas [...] a lingua comum galática q todas as raças sabem [...]
/// a lingua dos deuses [...] demora 3x mais [...] vc pode ensinar um outro jogador sua lingua, ele ganha automaticamente 10% de maestria e
/// um bonus de velocidade de aprendizado"*; e *"so poder usar as esferas de Namek aqueles q sabem pelomenos 75% da língua dos
/// Namekuseijins"*. As escolhas dele: uma lingua por raca (as criadas falam a de quem as cria, o mestico sabe as duas), ~2.000 falas pra
/// chegar a 100%, e o ensino da +10% e 2x pra sempre, uma vez por lingua.
///
/// TUDO AQUI E FUNCAO PURA DA FICHA: quem ouve, quem fala e quem ensina sao o servidor (`GameServer.Linguas.cs`), e quem desenha e o
/// cliente. A maestria das linguas APRENDIDAS mora na ficha (<see cref="Fighter.Linguas"/>, que vai pro save); a nativa, a Galactica e a dos
/// Deuses de quem tem a marca (<see cref="Fighter.godtongue"/>) valem 100% sem estar la.
/// </summary>
public static class Linguas
{
	/// <summary>A lingua comum galactica: todas as racas a sabem.</summary>
	public const string Galactica = "Galactic";

	/// <summary>A lingua dos Deuses: quem tem a marca (`godtongue`) a sabe; os outros a aprendem ouvindo, 3x mais devagar.</summary>
	public const string DosDeuses = "Gods";

	/// <summary>A lingua dos Namekuseijins -- a que as esferas de Namek pedem (o pedido 121).</summary>
	public const string Namekuseijin = "Namekian";

	/// <summary>Quanto uma fala OUVIDA ensina: +0,05% (a escolha do dono, ~2.000 falas pra chegar a 100%).</summary>
	public const double GanhoPorFala = 0.0005;

	/// <summary>A lingua dos Deuses se aprende ouvindo 3x mais devagar (o pedido 118).</summary>
	public const double RitmoDosDeuses = 1.0 / 3;

	/// <summary>Quem foi ensinado ganha isto na hora (o pedido 118: "automaticamente 10% de maestria").</summary>
	public const double BonusDoEnsino = 0.10;

	/// <summary>...e aprende aquela lingua 2x mais rapido, pra sempre (a escolha do dono).</summary>
	public const double RitmoDoEnsinado = 2;

	/// <summary>O quanto da lingua namekuseijin as esferas de Namek pedem (o pedido 121).</summary>
	public const double MaestriaDasEsferasDeNamek = 0.75;

	/// <summary>A lingua nativa de uma raca: uma por raca, e as criadas falam a de quem as cria (Android e Bio-Android a humana, Saibaman a saiyajin).</summary>
	public static string NativaDaRaca(string raca) => raca switch
	{
		"Android" or "BioAndroid" => "Human",
		"Saibaman" => "Saiyan",
		_ => raca,
	};

	/// <summary>As linguas nativas de um corpo: a da raca -- e o meio-Saiyajin nasce sabendo as duas (a saiyajin e a humana).</summary>
	public static IEnumerable<string> Nativas(Fighter f)
	{
		if (f.Race == Forms.Catalogo.RacaMeioSaiyajin)
		{
			yield return "Saiyan";
			yield return "Human";
			yield break;
		}
		yield return NativaDaRaca(f.Race);
	}

	/// <summary>QUANTO DESTA LINGUA O CORPO ENTENDE, de 0 a 1: a Galactica e a nativa inteiras, a dos Deuses de quem tem a marca, e o resto do que aprendeu.</summary>
	public static double Maestria(Fighter f, string lingua)
	{
		if (lingua == Galactica) return 1;
		if (lingua == DosDeuses && f.godtongue) return 1;
		foreach (string n in Nativas(f))
			if (n == lingua) return 1;
		return Math.Clamp(f.Linguas.GetValueOrDefault(lingua), 0, 1);
	}

	/// <summary>O corpo pode FALAR nesta lingua (o botao do chat a oferece)? So a que ele sabe inteira.</summary>
	public static bool PodeFalar(Fighter f, string lingua) => Maestria(f, lingua) >= 1;

	/// <summary>
	/// O OUVIDO: uma fala ouvida nesta lingua ensina um pouco -- <see cref="GanhoPorFala"/>, 3x menos na dos Deuses e 2x mais na que alguem
	/// ensinou. Devolve a maestria de depois.
	/// </summary>
	public static double Ouvir(Fighter f, string lingua)
	{
		double m = Maestria(f, lingua);
		if (m >= 1) return 1;
		double ganho = GanhoPorFala * (lingua == DosDeuses ? RitmoDosDeuses : 1) * (f.LinguasEnsinadas.Contains(lingua) ? RitmoDoEnsinado : 1);
		double novo = Math.Min(1, f.Linguas.GetValueOrDefault(lingua) + ganho);
		f.Linguas[lingua] = novo;
		return novo;
	}

	/// <summary>
	/// A LICAO: +10% na hora e 2x mais rapido pra sempre, uma vez por lingua. Falso quando nao ha o que ensinar (o aluno ja sabe a lingua
	/// inteira, ou ja foi ensinado nela).
	/// </summary>
	public static bool Ensinar(Fighter aluno, string lingua)
	{
		if (Maestria(aluno, lingua) >= 1 || aluno.LinguasEnsinadas.Contains(lingua)) return false;
		aluno.LinguasEnsinadas.Add(lingua);
		aluno.Linguas[lingua] = Math.Min(1, aluno.Linguas.GetValueOrDefault(lingua) + BonusDoEnsino);
		return true;
	}

	// =====================================================================
	// O EMBARALHADOR
	// =====================================================================
	/// <summary>
	/// O QUE QUEM OUVE ENTENDE desta fala, com esta maestria. Palavra a palavra:
	///   * a palavra e ENTENDIDA quando o sorteio dela (fixo pela lingua e pela palavra) fica abaixo da maestria -- entao a mesma palavra,
	///     uma vez entendida, continua entendida conforme a maestria sobe, e as mais comuns aparecem primeiro pra quem ouve muito;
	///   * a que nao e entendida vira um VOCABULO da lingua: silabas proprias dela, sempre as mesmas pra mesma palavra (a lingua soa como
	///     lingua, e nao como ruido), com as primeiras letras certas na proporcao da maestria -- "as palavras vao ficando menos confusas".
	/// Pontuacao, espacos e numeros passam como estao. Com a maestria inteira, o texto volta igual.
	/// </summary>
	public static string Embaralhar(string texto, string lingua, double maestria)
	{
		if (maestria >= 1 || texto.Length == 0) return texto;
		var sb = new StringBuilder(texto.Length + 8);
		int i = 0;
		while (i < texto.Length)
		{
			if (!char.IsLetter(texto[i]))
			{
				sb.Append(texto[i]);
				i++;
				continue;
			}
			int ini = i;
			while (i < texto.Length && char.IsLetter(texto[i])) i++;
			sb.Append(PalavraOuvida(texto[ini..i], lingua, maestria));
		}
		return sb.ToString();
	}

	/// <summary>Uma palavra, pelo ouvido de quem tem esta maestria. Ver <see cref="Embaralhar"/>.</summary>
	private static string PalavraOuvida(string palavra, string lingua, double maestria)
	{
		ulong h = Hash(lingua, palavra.ToLowerInvariant());
		if (h % 10_000 / 10_000.0 < maestria) return palavra;

		string falso = Vocabulo(palavra.Length, lingua, h);
		int certas = Math.Min((int)Math.Floor(palavra.Length * Math.Max(maestria, 0) * 0.5), palavra.Length);
		string r = palavra[..certas] + falso[certas..];
		return char.IsUpper(palavra[0]) ? char.ToUpperInvariant(r[0]) + r[1..] : r;
	}

	/// <summary>
	/// O VOCABULO: silabas da lingua (consoantes e vogais escolhidas pelo nome dela, entao cada lingua tem o seu som) ate o tamanho da
	/// palavra, sorteadas pela palavra -- a mesma palavra soa sempre igual.
	/// </summary>
	private static string Vocabulo(int tamanho, string lingua, ulong semente)
	{
		const string Consoantes = "bcdfghjklmnprstvzxkq";
		const string Vogais = "aeiouy";
		ulong hl = Hash(lingua, "som");
		var cs = new StringBuilder();
		for (int k = 0; k < 7; k++) cs.Append(Consoantes[(int)((hl >> (k * 5)) % (ulong)Consoantes.Length)]);
		var vs = new StringBuilder();
		for (int k = 0; k < 3; k++) vs.Append(Vogais[(int)((hl >> (40 + k * 7)) % (ulong)Vogais.Length)]);

		var sb = new StringBuilder(tamanho + 2);
		ulong s = semente | 1;
		while (sb.Length < tamanho)
		{
			s ^= s << 13; s ^= s >> 7; s ^= s << 17;
			sb.Append(cs[(int)(s % (ulong)cs.Length)]);
			if (sb.Length < tamanho) sb.Append(vs[(int)((s >> 8) % (ulong)vs.Length)]);
		}
		return sb.ToString(0, tamanho);
	}

	/// <summary>FNV-1a de 64 bits -- fixo entre processos (o `string.GetHashCode` do .NET muda a cada execucao).</summary>
	private static ulong Hash(string a, string b)
	{
		ulong h = 14695981039346656037UL;
		foreach (char c in a) { h ^= c; h *= 1099511628211UL; }
		h ^= '|'; h *= 1099511628211UL;
		foreach (char c in b) { h ^= c; h *= 1099511628211UL; }
		return h;
	}

	// =====================================================================
	// OS NOMES
	// =====================================================================
	/// <summary>O nome da lingua na tela, em portugues -- o que vai em "a língua {0}" (os avisos) e no <see cref="Rotulo"/>.</summary>
	public static string NomeDe(string lingua) => lingua switch
	{
		Galactica => "Galáctica",
		DosDeuses => "dos Deuses",
		"Saiyan" => "Saiyajin",
		"Namekian" => "Namekuseijin",
		"Human" => "Terráquea",
		"Frost Demon" => "dos Demônios do Frio",
		"Kai" => "Kaioshin",
		"Demon" => "Demoníaca",
		"Demigod" => "dos Semideuses",
		"Arlian" => "Arliana",
		"Tsujin" => "Tsufurujin",
		"Kanassa" => "Kanassana",
		"Heran" => "Herana",
		"Alien" => "Alienígena",
		"Shapeshifter" => "dos Metamorfos",
		"SpiritDoll" => "das Bonecas Espirituais",
		_ => lingua,
	};

	/// <summary>
	/// O ROTULO da lingua: a etiqueta da fala ("[língua Saiyajin] ...") e o botao do chat. A frase inteira, e nao so o nome: "[dos Deuses]"
	/// sozinho nao diria o que e, e o ingles a monta inteira pelo dicionario ("Saiyan language", "Gods' language").
	/// </summary>
	public static string Rotulo(string lingua) => $"língua {NomeDe(lingua)}";

	// =====================================================================
	// (2026-12-09, o pedido 354) O NPC QUE ENSINA A LINGUA DELE
	// =====================================================================
	// O dono: *"e adicione uma opcoes em npcs ao qual eles possam assim como treinar spar com vc, ensinar a lingua natal deles assim como um
	// player pode te ensinar, npcs kaioshins sabem a lingua dos deuses entao jogador pode pedir pra eles, mas claro, a chance do npc aceitar
	// isso depende do karma e da reputacao naquele planeta"*. Aqui mora a regra: o botao, a chance e as falas. Quem confere quem pede, quem
	// ensina, a recusa do dia e a licao e o servidor (`GameServer.Linguas.cs`, `PedirALinguaAoNpc`).

	/// <summary>O molde dos cinco Kaioshins do Ceu (`npcs.json`): os unicos NPCs que ensinam tambem a lingua dos Deuses.</summary>
	public const string MoldeDoKaioshin = "supremo_kaioh";

	/// <summary>A chave do menu E do Kaioshin (`Interacoes.De`): so a lingua.</summary>
	public const string TipoDoKaioshin = "Kaioshin_Lingua";

	/// <summary>O verbo do botao (`Forma.Lista`): vazio, pergunta as linguas que o NPC ensina; com o <see cref="Rotulo"/> de uma, pede aquela.</summary>
	public const string VerboPedirAoNpc = "lingua_npc";

	/// <summary>O rotulo do botao -- os robos o acham por aqui.</summary>
	public const string RotuloAprender = "Aprender a língua";

	/// <summary>O botao, no menu do habitante e do amigo (ao lado do "Treinar", `Npc.Amizade`) e no do Kaioshin.</summary>
	public static readonly Tech.Interacoes.Acao AprenderComONpc = new(RotuloAprender, VerboPedirAoNpc, "",
		"peça que ele te ensine a língua dele: +10% na hora e 2x mais rápido pra sempre -- se ele aceitar", Tech.Interacoes.Forma.Lista);

	/// <summary>O menu do Kaioshin: so a lingua (a nativa dele e a dos Deuses).</summary>
	public static readonly Tech.Interacoes.Acao[] AcoesDoKaioshin = [AprenderComONpc];

	/// <summary>
	/// Abaixo deste karma NINGUEM ensina a lingua dos Deuses -- o mesmo 50 do Kaioken do Sr. Kaioh (`NpcsDeConversa`). O dono: *"com karma
	/// alto o suficiente eles podem ajudar"*.
	/// </summary>
	public const int KarmaDaLinguaDosDeuses = 50;

	/// <summary>
	/// A dos Deuses fica SEMPRE pelo menos isto abaixo da nativa do mesmo NPC, com o mesmo karma e a mesma reputacao -- o dono: *"vai ser
	/// mais dificil convencer eles a ensinarem a lingua dos deuses q a nativa"*.
	/// </summary>
	public const double MargemDosDeuses = 0.15;

	/// <summary>
	/// A CHANCE DO NPC ACEITAR ENSINAR esta lingua, de 0 a 1, pelo karma de quem pede (-100 a 100) e pela reputacao da conta com o povo do
	/// NPC (a de heroi, <see cref="Social.Reputacao.LimiarDeHeroi"/>, ja conta inteira; a de vilao tira na mesma medida).
	/// A NATIVA: 50% no neutro, o karma mexe 30 pontos e a reputacao 15, entre 5% e 95%.
	/// A DOS DEUSES: zero abaixo de <see cref="KarmaDaLinguaDosDeuses"/>; dali ao karma 100 sobe de 20% a 80%, a reputacao mexe 10 pontos,
	/// o teto e 85% -- e nunca passa da nativa menos <see cref="MargemDosDeuses"/>. Em %, pela reputacao -50 / -25 / 0 / 25 / 50:
	///   nativa, karma -100:  5    / 12,5 / 20   / 27,5 / 35
	///   nativa, karma 0:     35   / 42,5 / 50   / 57,5 / 65
	///   nativa, karma 49:    49,7 / 57,2 / 64,7 / 72,2 / 79,7
	///   nativa, karma 50:    50   / 57,5 / 65   / 72,5 / 80
	///   nativa, karma 75:    57,5 / 65   / 72,5 / 80   / 87,5
	///   nativa, karma 100:   65   / 72,5 / 80   / 87,5 / 95
	///   Deuses, karma 49 ou menos: 0 em todas
	///   Deuses, karma 50:    10   / 15   / 20   / 25   / 30
	///   Deuses, karma 75:    40   / 45   / 50   / 55   / 60
	///   Deuses, karma 100:   50   / 57,5 / 65   / 72,5 / 80
	/// A `--linguasteste` (L16d) varre karma e reputacao alem dos extremos e confere: a dos Deuses sempre abaixo da nativa.
	/// </summary>
	public static double ChanceDeEnsinar(string lingua, int karma, double reputacao)
	{
		double rep = Math.Clamp(reputacao / Social.Reputacao.LimiarDeHeroi, -1, 1);
		int k = Math.Clamp(karma, Social.Karma.Piso, Social.Karma.Teto);
		double nativa = Math.Clamp(0.5 + 0.3 * k / 100.0 + 0.15 * rep, 0.05, 0.95);
		if (lingua != DosDeuses) return nativa;
		if (k < KarmaDaLinguaDosDeuses) return 0;
		double rampa = Math.Clamp(0.2 + 0.6 * (k - KarmaDaLinguaDosDeuses) / (double)(Social.Karma.Teto - KarmaDaLinguaDosDeuses) + 0.1 * rep, 0.05, 0.85);
		return Math.Min(rampa, nativa - MargemDosDeuses);
	}

	/// <summary>(o servidor) Ninguem que ensine ao alcance: a pergunta volta vazia, com esta frase.</summary>
	public const string FraseSemNpcAoLado = "não há ninguém ao seu lado pra te ensinar uma língua.";

	/// <summary>
	/// (o servidor) O NPC nao tem lingua que este jogador ainda nao saiba inteira, ou em que nao foi ensinado. `{0}` = o nome do NPC. Nao e
	/// "voce ja sabe a lingua de {0}": o molde "voce ja sabe a lingua {0}, ou ja foi ensinado nela." do ensino entre jogadores pegaria a
	/// frase no tradutor com o "de Fulano" no lugar da lingua.
	/// </summary>
	public const string FraseJaSabe = "{0} não tem mais nenhuma língua pra te ensinar.";

	/// <summary>(o servidor) O pedido de uma lingua que o NPC nao ensina (um cliente mexido, ou a lista velha). `{0}` = o nome do NPC.</summary>
	public const string FraseNaoTemEssa = "{0} não tem essa língua pra te ensinar (ou você já a sabe).";

	// AS FALAS DO NPC (pelo `Falar`, da boca dele): o habitante as diz na nativa dele (embaralhadas pra quem nao a sabe, como as do presente
	// e do treino) e o Kaioshin na Galactica (todo mundo entende). O dono: *"nao diga quanto de karma o jogador precisa de forma direta, seja
	// sutil dizendo q ele n sente pureza o suficiente no coracao desse jogador ou algo do tipo, pode criar algumas variacoes pra n ficar mt
	// direto"* -- nenhuma tem numero, karma ou reputacao (`--linguasteste` L18a), e o servidor sorteia uma de cada grupo.

	/// <summary>A recusa da nativa (o habitante e o Kaioshin): sutil -- nenhuma diz o karma ou a reputacao.</summary>
	public static readonly string[] FalasDaRecusa =
	[
		"Hum... ainda não confio em você o bastante pra isso.",
		"A língua do meu povo não se ensina a qualquer um.",
		"Não sei se você merece as nossas palavras. Hoje não.",
		"Tem algo em você que me deixa com o pé atrás...",
	];

	/// <summary>A recusa da lingua dos Deuses (abaixo do karma, ou pelo dado): a pureza do coracao, sem numero nenhum.</summary>
	public static readonly string[] FalasDaPurezaQueFalta =
	[
		"Não sinto pureza suficiente no seu coração.",
		"A língua dos deuses não se abre a um coração turvo.",
		"Há sombras demais em você para estas palavras.",
		"Volte quando o seu espírito estiver mais limpo.",
	];

	/// <summary>Quem ja ouviu "nao" hoje pede a mesma lingua de novo (a qualquer NPC).</summary>
	public static readonly string[] FalasDeOutroDia =
	[
		"Hoje não. Volte outro dia.",
		"Agora não é um bom momento. Quem sabe amanhã.",
	];

	/// <summary>O NPC aceita ensinar a nativa.</summary>
	public static readonly string[] FalasDoEnsino =
	[
		"Está bem. Preste atenção nas palavras.",
		"Certo, vou te ensinar o básico. Ouça com cuidado.",
	];

	/// <summary>O Kaioshin aceita ensinar a lingua dos Deuses.</summary>
	public static readonly string[] FalasDoEnsinoDosDeuses =
	[
		"Seu coração é puro. Ouça a língua dos deuses...",
		"Vejo luz em você. Estas palavras agora também são suas.",
	];

	// A NARRACAO DO RESULTADO (pelo `Avisar`, so pra quem pediu, legivel em qualquer lingua): sem numero, sem karma, sem reputacao. `{0}` = o
	// nome do NPC, `{1}` = o nome da lingua (`NomeDe`).
	public const string NarracaoDaRecusa = "{0} se recusa a te ensinar a língua {1} hoje.";
	public const string NarracaoDeOutroDia = "{0} já recusou te ensinar a língua {1} hoje: tente outro dia.";
	public const string NarracaoDoEnsino = "{0} te ensina o básico da língua {1}: daqui pra frente você a aprende bem mais rápido.";
}
