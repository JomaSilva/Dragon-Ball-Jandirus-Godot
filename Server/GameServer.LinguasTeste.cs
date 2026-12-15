using Godot;
using Jandirus.Core.Races;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// BANCADA `--linguasteste` (2026-10-27) -- os pedidos 118 e 121 do dono: as linguas do say e as esferas de Namek. Roda no BOOT, com corpos
/// de PESSOA forjados (conta e slot: `EhPessoa`) lado a lado, e mede pela porta de producao -- o verbo do botao (`lingua_falar:`), a fala
/// digitada (`Falar`) e o que cada ouvinte RECEBEU (`EscutaDeEntregas`, depois do embaralhador):
///   L1  o Saiyajin troca o say pra lingua saiyajin pelo verbo do botao;
///   L2  o Humano (0%) le a fala EMBARALHADA, sem nenhuma palavra inteira -- e o outro Saiyajin le inteira; (2026-11-01, o pedido 221) as
///       duas SEM a etiqueta da lingua;
///   L3  ouvir ensina: o Humano sobe +0,05% (o ganho de uma fala);
///   L4  na Galactica todo mundo le inteiro, sem etiqueta;
///   L5  com 100% de maestria o Humano le inteiro, e com 50% le uma parte;
///   L6  o ENSINO: o Saiyajin oferece a lingua, o Humano aceita -- +10% na hora, e passa a aprender 2x mais rapido;
///   L7  a lingua dos DEUSES se aprende 3x mais devagar; as nativas: o meio-Saiyajin sabe as duas, o Androide fala a humana;
///   L8  (121) as esferas de Namek recusam quem sabe 70% da lingua namekuseijin, com a frase -- e com 75% essa frase nao sai.
///   L9  (170) os cargos divinos falam todas as linguas.
///   L10 (221) o HABITANTE fala a nativa dele: a fala automatica de um habitante saiyajin chega embaralhada ao Humano (que aprende) e inteira
///       ao Saiyajin; o mesmo corpo como chefe de saga, ou como alma do Outro Mundo, fala a Galactica.
///   L11 (306) quem COMPLETA a lingua dos Deuses ouvindo passa a fala-la naquela fala: a marca do Super Shenron liga e a frase sai uma vez;
///       antes, as duas guardas do `Mandar`: a fala que completa OUTRA lingua (L11a) e a dos Deuses que nao a completa (L11b) nao conferem.
///   L12-L18 (2026-12-09, o pedido 354) O NPC QUE ENSINA A LINGUA DELE, pelo verbo `lingua_npc`: o botao no menu do habitante, do amigo e
///       do Kaioshin (L12); quem ensina -- o Kaioshin de verdade, de pe, com a folga do menu aberto e sem roubar o menu do habitante (L13);
///       o Kaioshin fala a Galactica (L14); o habitante: a pergunta, a recusa com a fala na nativa e a narracao, o "nao" do dia, a licao, as
///       guardas e o NPC ocupado (L15); a chance: a tabela, o karma, a reputacao do planeta natal e a varredura (L16); o Kaioshin: a dele e
///       a dos Deuses, a pureza e a marca (L17); as falas sem numero e com ingles (L18).
///
///     Godot --headless --path . --server --port 11731 --linguasteste
/// </summary>
public sealed partial class GameServer
{
	private int _lgOk, _lgFalhou;
	private const int IdBaseDasLinguasDeTeste = 93_400;

	private void AfirmarLg(string oque, bool passou, string detalhe = "")
	{
		if (passou) { _lgOk++; GD.Print($"[linguas]   OK    {oque}"); return; }
		_lgFalhou++;
		GD.PrintErr($"[linguas]   FALHA {oque}   {detalhe}");
	}

	public void RodarBancadaDasLinguas()
	{
		_lgOk = _lgFalhou = 0;
		GD.Print("[linguas] ================ AS LINGUAS DO SAY E AS ESFERAS DE NAMEK (dono, 2026-10-27) ================");

		ZoneKey zona = ZoneKey.Premade("Namek");
		var corpos = new List<ServerPlayer>();
		ServerPlayer Forjar(int i, string nome, string raca, float tilesX)
		{
			var p = new ServerPlayer
			{
				Id = IdBaseDasLinguasDeTeste + i, Peer = null, Name = nome, Race = raca, Genero = "Male", Idade = 25, Zone = zona,
				Pos = new Vec2(tilesX * ZoneCollision.TileSize, 0), Conta = $"bancada_linguas_{i}", Slot = 0,
				Ficha = new Jandirus.Core.Stats.Fighter { Race = raca, BP = 10_000 }, Livro = new Jandirus.Core.Skills.SkillBook(),
			};
			p.Ficha.Class = "Normal";
			PorNoMundo(p);
			corpos.Add(p);
			return p;
		}

		ServerPlayer sai = Forjar(1, "bancada: o saiyajin", "Saiyan", 0);
		ServerPlayer hum = Forjar(2, "bancada: o humano", "Human", 1);
		ServerPlayer sai2 = Forjar(3, "bancada: o outro saiyajin", "Saiyan", 2);
		const string Frase = "o planeta inteiro ouviu o grito do guerreiro";

		// O QUE CADA UM RECEBEU desta fala (o `Mandar` registra por ouvinte, depois do embaralhador). `digitada` falso = a fala do jogo (a do NPC).
		Dictionary<int, string> Dizer(ServerPlayer quem, string texto, bool digitada = true)
		{
			var entregas = new List<(int Para, string Autor, string Texto)>();
			EscutaDeEntregas = entregas;
			try
			{
				_ultimaFala.Remove(quem.Id);
				Falar(quem, Protocol.Fala.Diz, texto, digitada);
			}
			finally { EscutaDeEntregas = null; }
			return entregas.GroupBy(e => e.Para).ToDictionary(g => g.Key, g => g.Last().Texto);
		}

		try
		{
			// ---- L1) o botao
			UsarVerboDeLingua(sai, VerboDaLinguaFalar + "Saiyan");
			AfirmarLg("L1. o verbo do botao troca o say do Saiyajin pra lingua saiyajin (a nativa dele)", LinguaDaFala(sai) == "Saiyan", LinguaDaFala(sai));

			// ---- L2/L3) o humano a 0%, o outro saiyajin, e o ganho
			double antes = Linguas.Maestria(hum.Ficha, "Saiyan");
			var rec = Dizer(sai, Frase);
			string doHumano = rec.GetValueOrDefault(hum.Id, ""), doSaiyajin = rec.GetValueOrDefault(sai2.Id, "");
			bool semPalavraInteira = Frase.Split(' ').Where(w => w.Length > 2).All(w => !doHumano.Split(' ', '[', ']').Contains(w));
			// (2026-11-01, o pedido 221) SEM A ETIQUETA: *"tira o [lingua falada]"* -- nem o "[língua Saiyajin]" de antes, nem colchete nenhum
			AfirmarLg("L2. o HUMANO (0%) le a fala EMBARALHADA, sem nenhuma palavra inteira -- e SEM a etiqueta [língua Saiyajin] (o pedido 221)",
					  doHumano.Length > 0 && !doHumano.Contains('[') && !doHumano.Contains("língua") && doHumano != Frase && semPalavraInteira, doHumano);
			AfirmarLg("...e o outro SAIYAJIN le inteira, sem a etiqueta", doSaiyajin == Frase, doSaiyajin);
			AfirmarLg("L3. ouvir ensina: o Humano sobe o ganho de uma fala (+0,05%)",
					  Math.Abs(Linguas.Maestria(hum.Ficha, "Saiyan") - antes - Linguas.GanhoPorFala) < 1e-9,
					  $"{antes:0.#####} -> {Linguas.Maestria(hum.Ficha, "Saiyan"):0.#####}");

			// ---- L4) a Galactica
			UsarVerboDeLingua(sai, VerboDaLinguaFalar + Linguas.Galactica);
			rec = Dizer(sai, Frase);
			AfirmarLg("L4. na GALACTICA todo mundo le inteiro, sem etiqueta", rec.GetValueOrDefault(hum.Id) == Frase && rec.GetValueOrDefault(sai2.Id) == Frase,
					  rec.GetValueOrDefault(hum.Id, ""));

			// ---- L5) a maestria inteira e a metade
			UsarVerboDeLingua(sai, VerboDaLinguaFalar + "Saiyan");
			hum.Ficha.Linguas["Saiyan"] = 1;
			string cem = Dizer(sai, Frase).GetValueOrDefault(hum.Id, "");
			hum.Ficha.Linguas["Saiyan"] = 0.5;
			string meio = Dizer(sai, Frase).GetValueOrDefault(hum.Id, "");
			string[] palavras = Frase.Split(' ');
			int inteiras = meio.Split(' ').Count(w => palavras.Contains(w));
			AfirmarLg("L5. com 100% o Humano le inteiro; com 50% le UMA PARTE das palavras (nem todas, nem nenhuma)",
					  cem == Frase && inteiras > 0 && inteiras < palavras.Length, $"100%: {cem} | 50%: {meio} ({inteiras} inteiras)");

			// ---- L6) o ensino
			hum.Ficha.Linguas.Remove("Saiyan");
			hum.Ficha.LinguasEnsinadas.Clear();
			hum.Pos = sai.Pos + new Vec2(ZoneCollision.TileSize, 0);
			sai.Facing = Jandirus.Core.World.Facing.East;
			UsarVerboDeLingua(sai, VerboDaLinguaEnsinar);
			UsarVerboDeLingua(hum, VerboDaLinguaAceitar);
			double ensinada = Linguas.Maestria(hum.Ficha, "Saiyan");
			Linguas.Ouvir(hum.Ficha, "Saiyan");
			double depois = Linguas.Maestria(hum.Ficha, "Saiyan");
			AfirmarLg("L6. o ENSINO: o Saiyajin oferece, o Humano aceita -- +10% na hora, e passa a aprender 2x mais rapido",
					  Math.Abs(ensinada - Linguas.BonusDoEnsino) < 1e-9 && hum.Ficha.LinguasEnsinadas.Contains("Saiyan")
					  && Math.Abs(depois - ensinada - 2 * Linguas.GanhoPorFala) < 1e-9, $"ensinada {ensinada:0.####}, depois de uma fala {depois:0.#####}");

			// ---- L7) os Deuses e as nativas
			double d0 = Linguas.Maestria(hum.Ficha, Linguas.DosDeuses);
			Linguas.Ouvir(hum.Ficha, Linguas.DosDeuses);
			var meioSai = new Jandirus.Core.Stats.Fighter { Race = Jandirus.Core.Forms.Catalogo.RacaMeioSaiyajin };
			var andro = new Jandirus.Core.Stats.Fighter { Race = "Android" };
			AfirmarLg("L7. a lingua dos DEUSES se aprende 3x mais devagar; o meio-Saiyajin sabe a saiyajin e a humana; o Androide fala a humana",
					  Math.Abs(Linguas.Maestria(hum.Ficha, Linguas.DosDeuses) - d0 - Linguas.GanhoPorFala / 3) < 1e-9
					  && Linguas.Maestria(meioSai, "Saiyan") == 1 && Linguas.Maestria(meioSai, "Human") == 1
					  && Linguas.Maestria(andro, "Human") == 1 && Linguas.Maestria(andro, "Android") < 1,
					  $"deuses +{Linguas.Maestria(hum.Ficha, Linguas.DosDeuses) - d0:0.########}");

			// ---- L8) (121) as esferas de Namek
			OAsEsferasDeNamekPedemALingua(hum);

			// ---- L9) (2026-10-29, o pedido 170) os cargos divinos falam todas as linguas
			OsCargosDivinosFalamTodasAsLinguas(hum, sai2);

			// ---- L10) (2026-11-01, o pedido 221) o habitante fala a nativa dele
			Jandirus.Core.Npc.MoldeDeNpc? moldeHabitante = _moldes?.Todos.FirstOrDefault(m => m.Tipo == Jandirus.Core.Npc.TipoDeNpc.Cidadao && !m.EhChefe && !m.Alma);
			Jandirus.Core.Npc.MoldeDeNpc? moldeChefe = _moldes?.Todos.FirstOrDefault(m => m.Tipo == Jandirus.Core.Npc.TipoDeNpc.Chefe);
			Jandirus.Core.Npc.MoldeDeNpc? moldeAlma = _moldes?.Todos.FirstOrDefault(m => m.Tipo == Jandirus.Core.Npc.TipoDeNpc.Cidadao && m.Alma);
			if (moldeHabitante == null || moldeChefe == null || moldeAlma == null)
				AfirmarLg("L10. (montagem) ha moldes de habitante, de chefe e de alma", false,
						  $"habitante {moldeHabitante?.Id}, chefe {moldeChefe?.Id}, alma {moldeAlma?.Id}");
			else
			{
				// um corpo de NPC: sem dono na tela e com papel (`EhNpcDoMundo`) -- entao nao e pessoa, e a fala dele e do jogo (`digitada` falso)
				ServerPlayer hab = Forjar(4, "bancada: o habitante saiyajin", "Saiyan", 3);
				hab.Papel = new Jandirus.Core.Npc.PapelDeNpc(moldeHabitante, 1);
				hum.Ficha.Linguas.Remove("Saiyan");
				hum.Ficha.LinguasEnsinadas.Clear();
				double antesDoHabitante = Linguas.Maestria(hum.Ficha, "Saiyan");
				var doHabitante = Dizer(hab, Frase, digitada: false);
				string humOuviu = doHabitante.GetValueOrDefault(hum.Id, ""), saiOuviu = doHabitante.GetValueOrDefault(sai2.Id, "");
				bool nenhumaInteira = Frase.Split(' ').Where(w => w.Length > 2).All(w => !humOuviu.Split(' ').Contains(w));
				AfirmarLg("L10. (221) **O HABITANTE SAIYAJIN FALA A NATIVA DELE**: a fala do jogo dele chega EMBARALHADA ao Humano (0%), sem etiqueta -- "
						  + "e o Humano aprende ouvindo (+0,05%)",
						  !EhPessoa(hab) && humOuviu.Length > 0 && humOuviu != Frase && nenhumaInteira && !humOuviu.Contains('[')
						  && Math.Abs(Linguas.Maestria(hum.Ficha, "Saiyan") - antesDoHabitante - Linguas.GanhoPorFala) < 1e-9,
						  $"pessoa {EhPessoa(hab)} | o humano: {humOuviu} | {antesDoHabitante:0.#####} -> {Linguas.Maestria(hum.Ficha, "Saiyan"):0.#####}");
				AfirmarLg("...e o SAIYAJIN a le inteira", saiOuviu == Frase, saiOuviu);

				hab.Papel = new Jandirus.Core.Npc.PapelDeNpc(moldeChefe, 1);
				string doChefe = Dizer(hab, Frase, digitada: false).GetValueOrDefault(hum.Id, "");
				hab.Papel = new Jandirus.Core.Npc.PapelDeNpc(moldeAlma, 1);
				string daAlma = Dizer(hab, Frase, digitada: false).GetValueOrDefault(hum.Id, "");
				AfirmarLg("L10. ...o mesmo corpo como CHEFE DE SAGA, ou como ALMA do Outro Mundo, fala a Galactica: o Humano le inteiro",
						  doChefe == Frase && daAlma == Frase, $"chefe ({moldeChefe.Id}): {doChefe} | alma ({moldeAlma.Id}): {daAlma}");
				hum.Ficha.Linguas.Remove("Saiyan");
			}

			// ---- L11) (2026-12-07, o pedido 306) a lingua dos Deuses que se COMPLETA ouvindo liga a marca do Super Shenron naquela fala
			// O dono: *"mesmo aprendendo a lingua dos deuses nao da pra usar as super esferas, somente quem nasce ta conseguindo"*. O aprendiz
			// (Humano, sem cargo nem sangue) nasce a meia fala de completar a saiyajin e na metade da dos Deuses. As duas guardas de caminho
			// quente do `Mandar` so se medem pelo `_conferidasPeloOuvido` (o conferidor e idempotente): L11a e L11b.
			ServerPlayer aprendiz = Forjar(5, "bancada: o aprendiz", "Human", 1);
			aprendiz.Ficha.Linguas["Saiyan"] = 1 - Linguas.GanhoPorFala / 2;
			aprendiz.Ficha.Linguas[Linguas.DosDeuses] = 0.5;
			int conferidasNaSaiyajin = _conferidasPeloOuvido;
			UsarVerboDeLingua(sai, VerboDaLinguaFalar + "Saiyan");
			Dizer(sai, Frase);
			AfirmarLg("L11a. (306) **A FALA QUE COMPLETA OUTRA LINGUA NAO CONFERE A DOS DEUSES** (a guarda `lingua == DosDeuses` do `Mandar`)",
					  LinguaDaFala(sai) == "Saiyan" && Linguas.PodeFalar(aprendiz.Ficha, "Saiyan") && _conferidasPeloOuvido == conferidasNaSaiyajin,
					  $"lingua {LinguaDaFala(sai)}, saiyajin {Linguas.Maestria(aprendiz.Ficha, "Saiyan"):0.#####}, "
					  + $"conferidas {conferidasNaSaiyajin} -> {_conferidasPeloOuvido}");

			sai.Ficha.godtongue = true;
			UsarVerboDeLingua(sai, VerboDaLinguaFalar + Linguas.DosDeuses);
			int conferidasNaMetade = _conferidasPeloOuvido;
			Dizer(sai, Frase);
			double metadeDepois = Linguas.Maestria(aprendiz.Ficha, Linguas.DosDeuses);
			AfirmarLg("L11b. (306) **A FALA DOS DEUSES QUE NAO COMPLETA A LINGUA NAO CONFERE A MARCA** (a guarda `depois >= 1` do `Mandar`)",
					  LinguaDaFala(sai) == Linguas.DosDeuses && metadeDepois > 0.5 && metadeDepois < 1 && !aprendiz.Ficha.godtongue
					  && _conferidasPeloOuvido == conferidasNaMetade,
					  $"lingua {LinguaDaFala(sai)}, deuses 0,5 -> {metadeDepois:0.#####}, marca {aprendiz.Ficha.godtongue}, "
					  + $"conferidas {conferidasNaMetade} -> {_conferidasPeloOuvido}");

			aprendiz.Ficha.Linguas[Linguas.DosDeuses] = 1 - Linguas.GanhoPorFala * Linguas.RitmoDosDeuses / 2;
			bool faltavaPouco = !aprendiz.Ficha.godtongue && Linguas.Maestria(aprendiz.Ficha, Linguas.DosDeuses) < 1;
			int conferidasNaQueCompleta = _conferidasPeloOuvido;
			List<string> naQueCompleta = Ouvir(() => Dizer(sai, Frase));
			bool marcou = aprendiz.Ficha.godtongue;
			int conferidasDepois = _conferidasPeloOuvido;
			List<string> naSeguinte = Ouvir(() => Dizer(sai, Frase));
			string fraseDeQuemAprende = Jandirus.Core.Magic.LinguaDosDeuses.FraseAoAprender;
			AfirmarLg("L11. (306) **QUEM COMPLETA A LINGUA DOS DEUSES OUVINDO PASSA A FALA-LA NAQUELA FALA**: a marca do Super Shenron liga, o "
					  + "conferidor roda uma vez, a frase de quem aprende chega uma vez, e a fala seguinte nao a repete (a marca ja vale 1)",
					  LinguaDaFala(sai) == Linguas.DosDeuses && faltavaPouco && marcou && Linguas.PodeFalar(aprendiz.Ficha, Linguas.DosDeuses)
					  && conferidasDepois == conferidasNaQueCompleta + 1
					  && naQueCompleta.Count(t => t == fraseDeQuemAprende) == 1 && !naSeguinte.Contains(fraseDeQuemAprende),
					  $"lingua {LinguaDaFala(sai)}, faltava pouco {faltavaPouco}, marca {marcou}, conferidas {conferidasNaQueCompleta} -> "
					  + $"{conferidasDepois} | na que completa: {Ultimos(naQueCompleta)} | na seguinte: {Ultimos(naSeguinte)}");

			// ---- L12-L18) (2026-12-09, o pedido 354) o NPC que ensina a lingua dele -- o habitante e o Kaioshin
			OsNpcsEnsinamALingua(Forjar, Frase);
		}
		catch (Exception e) { AfirmarLg($"a bancada rodou inteira (estourou: {e.Message})", false, e.StackTrace ?? ""); }
		finally
		{
			LinguaDeNamekNaBancadaDeTeste = false;
			foreach (ServerPlayer p in corpos)
			{
				_linguaDaFala.Remove(p.Id);
				_licaoDeLingua.Remove(p.Id);
				_players.Remove(p.Id);
				ZoneList(zona.Hash).Remove(p);
			}
		}
		GD.Print($"[linguas] ================ {_lgOk} passaram, {_lgFalhou} falharam ================");
	}

	/// <summary>
	/// L9 (2026-10-29, o pedido 170): pela porta de producao (`ConferirALingua`, a do login e a da coroacao), o Kaio do Norte e o Deus da
	/// Destruicao passam a falar TODAS as linguas do universo a 100% (a de cada raca e a dos Deuses); o Rei Yemma (cargo divino, mas nao e
	/// Kaio) e quem nao tem cargo, nao.
	/// </summary>
	private void OsCargosDivinosFalamTodasAsLinguas(ServerPlayer kaio, ServerPlayer outro)
	{
		var antes = new Dictionary<string, string>(_tronos, StringComparer.OrdinalIgnoreCase);
		try
		{
			string[] todas = [.. LinguasDoUniverso()];
			string[] Faltam(ServerPlayer p) => [.. todas.Where(l => !Linguas.PodeFalar(p.Ficha, l))];

			kaio.Ficha.Linguas.Clear();
			outro.Ficha.Linguas.Clear();
			ConferirALingua(outro);
			AfirmarLg("L9. (montagem) sem cargo, o corpo NAO fala a lingua namekuseijin -- e as linguas do universo sao a de cada raca e a dos Deuses",
					  !Linguas.PodeFalar(outro.Ficha, "Namekian") && todas.Length > 5 && todas.Contains("Namekian") && todas.Contains(Linguas.DosDeuses),
					  $"{todas.Length}: {string.Join(", ", todas)}");

			_tronos["nkai"] = kaio.Conta;
			ConferirALingua(kaio);
			string[] doKaio = Faltam(kaio);
			_tronos.Remove("nkai");
			_tronos["godofdestruction"] = outro.Conta;
			ConferirALingua(outro);
			string[] doDeus = Faltam(outro);
			AfirmarLg($"L9. (170) **O KAIO DO NORTE E O DEUS DA DESTRUICAO FALAM TODAS AS {todas.Length} LINGUAS DO UNIVERSO A 100%** (*\"saiba falar "
					  + "todas as linguas do unvierso em 100%\"*), pelo login/coroacao", doKaio.Length == 0 && doDeus.Length == 0,
					  $"faltam ao Kaio: {string.Join(", ", doKaio)} | ao Deus: {string.Join(", ", doDeus)}");

			_tronos.Remove("godofdestruction");
			outro.Ficha.Linguas.Clear();
			_tronos["yemma"] = outro.Conta;
			ConferirALingua(outro);
			AfirmarLg("...e o REI YEMMA (cargo divino que nao e Kaio) continua sem a namekuseijin", !Linguas.PodeFalar(outro.Ficha, "Namekian"),
					  $"{Linguas.Maestria(outro.Ficha, "Namekian"):0.##}");
		}
		finally
		{
			_tronos.Clear();
			foreach ((string k, string v) in antes) _tronos[k] = v;
		}
	}

	/// <summary>L8: com as sete do set de Namek nas maos, 70% da lingua namekuseijin e recusado com a frase; com 75% a frase nao sai.</summary>
	private void OAsEsferasDeNamekPedemALingua(ServerPlayer pl)
	{
		SetDeEsferas? deNamek = _sets.Find(s => s.ZonaNome == "Namek");
		if (deNamek == null) { AfirmarLg("L8. (montagem) ha um set de esferas em Namek", false); return; }
		List<Esfera> sete = [.. _esferas.Where(e => e.Set == deNamek.Id)];
		var portadores = sete.ToDictionary(e => e, e => e.Portador);
		bool tinhaInvocacao = _invocacoes.ContainsKey(deNamek.Id);
		LinguaDeNamekNaBancadaDeTeste = true;
		try
		{
			foreach (Esfera e in sete) e.Portador = pl.Id;
			pl.Ficha.Linguas["Namekian"] = 0.70;
			List<string> com70 = Ouvir(() => InvocarODragao(pl));
			pl.Ficha.Linguas["Namekian"] = 0.75;
			List<string> com75 = Ouvir(() => InvocarODragao(pl));
			AfirmarLg("L8. (121) AS ESFERAS DE NAMEK pedem 75% da lingua: com 70% recusam, com a frase; com 75% essa frase nao sai",
					  sete.Count == Jandirus.Core.Magic.Esferas.Total
					  && com70.Any(s => s.Contains("só respondem a quem fala a língua dos Namekuseijins") && s.Contains("75%"))
					  && !com75.Any(s => s.Contains("só respondem a quem fala a língua dos Namekuseijins")),
					  $"70%: {string.Join(" | ", com70)} || 75%: {string.Join(" | ", com75)}");
		}
		finally
		{
			LinguaDeNamekNaBancadaDeTeste = false;
			foreach ((Esfera e, int p) in portadores) e.Portador = p;
			if (!tinhaInvocacao) _invocacoes.Remove(deNamek.Id);
			pl.Ficha.Linguas.Remove("Namekian");
		}
	}

	/// <summary>
	/// L12-L18 (2026-12-09, o pedido 354): O NPC QUE ENSINA A LINGUA DELE, pelo funil de producao (`Verbo`, o que o botao manda). O dado e o
	/// dia do mundo sao ganchos (`DadoDaLinguaDoNpcDeTeste`, `DiaDaLinguaDeTeste`); a fala do NPC e medida na boca (`EscutaDeFalas`) e no
	/// ouvido de quem pede (`EscutaDeEntregas`), a narracao no aviso. Seis corpos forjados em Namek: o Kaioshin e dois que pedem (x 40-43
	/// tiles), o habitante e dois que pedem (x 20-23). Cada regua zera o que mede e fixa o proprio dado. Os corpos saem no `finally` da
	/// bancada; as escutas, os ganchos, as recusas e a reputacao saem aqui.
	/// </summary>
	private void OsNpcsEnsinamALingua(Func<int, string, string, float, ServerPlayer> forjar, string frase)
	{
		Jandirus.Core.Npc.MoldeDeNpc? moldeKai = _moldes?.Get(Linguas.MoldeDoKaioshin), moldeHab = _moldes?.Get("cidadao");
		if (moldeKai == null || moldeHab == null)
		{
			AfirmarLg("L12m. (354) (montagem) ha os moldes do Kaioshin e do habitante comum", false, $"kaioshin {moldeKai?.Id}, habitante {moldeHab?.Id}");
			return;
		}
		ServerPlayer kai = forjar(6, "bancada: o kaioshin", "Kai", 40);
		ServerPlayer aprendiz = forjar(7, "bancada: o aprendiz kai", "Human", 41);
		ServerPlayer longe = forjar(8, "bancada: o de longe", "Human", 43);
		ServerPlayer hab = forjar(9, "bancada: o professor", "Saiyan", 20);
		ServerPlayer aluno = forjar(10, "bancada: o aluno", "Human", 21);
		ServerPlayer outro = forjar(11, "bancada: o parceiro", "Human", 23);
		var papelDoKai = new Jandirus.Core.Npc.PapelDeNpc(moldeKai, 1);
		kai.Papel = papelDoKai;
		hab.Papel = new Jandirus.Core.Npc.PapelDeNpc(moldeHab, 1);

		var escolhas = new List<(int Quem, string Verbo, List<string> Itens)>();
		var entregas = new List<(int Para, string Autor, string Texto)>();
		var faladas = new List<(int Quem, Protocol.Fala Canal, string Texto)>();
		var pacotes = new List<int>();
		List<string> avisos = [];
		const long Hoje = 1000;
		string[] ensinaveis = ["Saiyan", "Kai", Linguas.DosDeuses];
		ServerPlayer[] gente = [aprendiz, longe, aluno, outro];
		int[] npcs = [kai.Id, hab.Id];
		string ondeEsta = hab.Zone.Name ?? "";
		string[] planetasDaBancada = ["Vegeta", ondeEsta];
		Berco bercoDoHab = hab.Berco;
		Vec2 posDoKai = kai.Pos;
		string rotSai = Linguas.Rotulo("Saiyan"), rotKai = Linguas.Rotulo("Kai"), rotDeuses = Linguas.Rotulo(Linguas.DosDeuses);
		string nomeSai = Linguas.NomeDe("Saiyan"), nomeKai = Linguas.NomeDe("Kai"), nomeDeuses = Linguas.NomeDe(Linguas.DosDeuses);

		// O QUE A PERGUNTA DO BOTAO DEVOLVEU a este corpo (nulo = nenhuma lista saiu)
		List<string>? Lista(ServerPlayer p) => escolhas.FindLast(x => x.Quem == p.Id && x.Verbo == Linguas.VerboPedirAoNpc).Itens;
		// O BOTAO, pelo funil de producao: a pergunta (vazio) ou o pedido de uma lingua (o rotulo dela) -- com as escutas e o freio da fala zerados
		void Pedir(ServerPlayer p, string arg)
		{
			escolhas.Clear();
			entregas.Clear();
			faladas.Clear();
			pacotes.Clear();
			foreach (int id in npcs) _ultimaFala.Remove(id);
			avisos = Ouvir(() => Verbo(p, Linguas.VerboPedirAoNpc, arg));
		}
		List<string>? PerguntaDe(ServerPlayer p)
		{
			Pedir(p, "");
			return Lista(p);
		}
		// A FALA DO NPC na boca dele (o texto inteiro) e no ouvido de quem pede (o que ele leu, depois do embaralhador)
		string FalaDoNpc(ServerPlayer npc) => faladas.FindLast(x => x.Quem == npc.Id).Texto ?? "";
		string Recebeu(ServerPlayer ouvinte, ServerPlayer npc) => entregas.FindLast(x => x.Para == ouvinte.Id && x.Autor == npc.Name).Texto ?? "";
		string Ouvido(ServerPlayer quem, ServerPlayer ouvinte, string texto)
		{
			entregas.Clear();
			_ultimaFala.Remove(quem.Id);
			Falar(quem, Protocol.Fala.Diz, texto);
			return Recebeu(ouvinte, quem);
		}
		// QUEM PEDE, DO ZERO: nenhuma lingua aprendida, nenhuma licao, sem a marca, sem "nao" lembrado, com este karma
		void DoZero(ServerPlayer p, int karma)
		{
			p.Ficha.Linguas.Clear();
			p.Ficha.LinguasEnsinadas.Clear();
			p.Ficha.godtongue = false;
			p.Karma = karma;
			foreach (string l in ensinaveis) _recusaDaLinguaDoNpc.Remove(ChaveDaRecusaDaLingua(p.Assinatura, l));
		}
		bool Recusada(ServerPlayer p, string l) => _recusaDaLinguaDoNpc.ContainsKey(ChaveDaRecusaDaLingua(p.Assinatura, l));
		static bool Ensinado(ServerPlayer p, string l) => p.Ficha.LinguasEnsinadas.Contains(l);
		static bool Uma(string dita, string[] grupo) => Array.IndexOf(grupo, dita) >= 0;
		static bool NaFaixa(double m) => m >= Linguas.BonusDoEnsino && m < Linguas.BonusDoEnsino + 0.01;
		static bool Bate(double a, double b) => Math.Abs(a - b) < 1e-9;
		static double Nat(int k, double r) => Linguas.ChanceDeEnsinar("Saiyan", k, r);
		static double Deus(int k, double r) => Linguas.ChanceDeEnsinar(Linguas.DosDeuses, k, r);
		void DarReputacao(string planeta, ServerPlayer p, double pontos)
		{
			if (!_reputacao.TryGetValue(planeta, out Dictionary<string, double>? livro))
				_reputacao[planeta] = livro = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
			if (pontos == 0) livro.Remove(p.Conta);
			else livro[p.Conta] = pontos;
		}
		// O NPC OCUPADO: a fala e o aviso do "Treinar"
		bool Ocupado(ServerPlayer npc) => FalaDoNpc(npc) == "Agora não, estou ocupado." && avisos.Contains($"{npc.Name} está ocupado agora.");

		var escolhasDeAntes = EscutaDeEscolhas;
		var entregasDeAntes = EscutaDeEntregas;
		var faladasDeAntes = EscutaDeFalas;
		EscutaDeEscolhas = escolhas;
		EscutaDeEntregas = entregas;
		EscutaDeFalas = faladas;
		EscutaDoPacoteDasLinguas = pacotes;
		DiaDaLinguaDeTeste = Hoje;
		try
		{
			// ---- L12) o botao: no menu do habitante, no do amigo e no do Kaioshin -- a pergunta ao servidor (`Forma.Lista`)
			static bool BotaoDaLingua(string tipo) => Jandirus.Core.Tech.Interacoes.De(tipo).Any(
				a => a.Verbo == Linguas.VerboPedirAoNpc && a.Forma == Jandirus.Core.Tech.Interacoes.Forma.Lista);
			static bool BotaoDoTreino(string tipo) => Jandirus.Core.Tech.Interacoes.De(tipo).Any(a => a.Verbo == Jandirus.Core.Npc.Amizade.VerboTreinar);
			AfirmarLg("L12a. (354) **O HABITANTE TEM O 'APRENDER A LINGUA'** no menu E, ao lado do Treinar",
					  BotaoDaLingua(Jandirus.Core.Npc.Amizade.TipoDoHabitante) && BotaoDoTreino(Jandirus.Core.Npc.Amizade.TipoDoHabitante));
			AfirmarLg("L12b. (354) ...e o amigo (o laco cheio) tambem, com o Treinar",
					  BotaoDaLingua(Jandirus.Core.Npc.Amizade.TipoDoAmigo) && BotaoDoTreino(Jandirus.Core.Npc.Amizade.TipoDoAmigo));
			AfirmarLg("L12c. (354) **O KAIOSHIN TEM MENU E**, e e so o da lingua",
					  Jandirus.Core.Tech.Interacoes.De(Linguas.TipoDoKaioshin) is [_] && BotaoDaLingua(Linguas.TipoDoKaioshin));

			// ---- L13) quem ensina: o Kaioshin ao alcance (o apontador chama o `HabitanteAoAlcance`), so o de verdade e de pe, e a folga do menu
			DoZero(aprendiz, 0);
			(int Corpo, string Tipo, string Nome) apontado = HabitanteAoAlcance(aprendiz);
			int deLonge = HabitanteAoAlcance(longe).Corpo;
			AfirmarLg("L13a. (354) **A TECLA E APONTA O KAIOSHIN** com o menu da lingua a quem esta a um tile -- e nao a tres tiles",
					  apontado == (kai.Id, Linguas.TipoDoKaioshin, kai.Name) && deLonge == 0, $"a um tile {apontado}; a tres {deLonge}");

			bool SemKaioshin() => HabitanteAoAlcance(aprendiz).Corpo == 0 && PerguntaDe(aprendiz) is not { Count: > 0 };
			kai.Ficha.KO = true;
			bool caido = SemKaioshin();
			kai.Ficha.KO = false;
			kai.Ficha.dead = true;
			bool morto = SemKaioshin();
			kai.Ficha.dead = false;
			AfirmarLg("L13b. (354) o Kaioshin CAIDO ou MORTO nao e apontado nem ensina", caido && morto, $"caido {caido}; morto {morto}");

			kai.DonoDoClone = aprendiz.Id;
			bool copia = SemKaioshin();
			kai.DonoDoClone = 0;
			AfirmarLg("L13c. (354) **A COPIA DO KAIOSHIN NAO ENSINA** (a lembranca da mente tem dono): nem apontada, nem no clique", copia);

			kai.CerebroDaPosse = CerebroDeNascimento(papelDoKai);
			bool possuido = SemKaioshin();
			kai.CerebroDaPosse = null;
			AfirmarLg("L13d. (354) **O KAIOSHIN POSSUIDO NAO ENSINA** (a mente de outro no corpo dele): nem apontado, nem no clique", possuido);

			// a folga do menu aberto: o corpo apontado (o menu do Kaioshin) deu um passo -- a tres tiles ainda ensina, a cinco nao
			DoZero(aprendiz, 0);
			_divinoApontado[aprendiz.Id] = (aprendiz, kai.Id, Linguas.TipoDoKaioshin);
			kai.Pos = aprendiz.Pos + new Vec2(3 * ZoneCollision.TileSize, 0);
			bool naFolga = PerguntaDe(aprendiz) is { Count: > 0 };
			kai.Ficha.KO = true;
			bool caidoNaFolga = PerguntaDe(aprendiz) is not { Count: > 0 };
			kai.Ficha.KO = false;
			kai.DonoDoClone = aprendiz.Id;
			bool copiaNaFolga = PerguntaDe(aprendiz) is not { Count: > 0 };
			kai.DonoDoClone = 0;
			_divinoApontado[aprendiz.Id] = (longe, kai.Id, Linguas.TipoDoKaioshin);
			bool deOutro = PerguntaDe(aprendiz) is not { Count: > 0 };
			_divinoApontado[aprendiz.Id] = (aprendiz, kai.Id, Linguas.TipoDoKaioshin);
			kai.Pos = aprendiz.Pos + new Vec2(5 * ZoneCollision.TileSize, 0);
			bool foraDaFolga = PerguntaDe(aprendiz) is not { Count: > 0 } && avisos.Contains(Linguas.FraseSemNpcAoLado);
			// (2026-12-10, a critica da revisao do 354) a folga vale nos DOIS eixos e so na MESMA zona: a 5 tiles so no Y, ou a 3 tiles
			// com o Kaioshin noutra zona (o campo trocado e devolvido logo, sem mexer nas listas), o clique nao ensina
			kai.Pos = aprendiz.Pos + new Vec2(0, 5 * ZoneCollision.TileSize);
			bool foraNoY = PerguntaDe(aprendiz) is not { Count: > 0 } && avisos.Contains(Linguas.FraseSemNpcAoLado);
			var zonaDoKai = kai.Zone;
			kai.Pos = aprendiz.Pos + new Vec2(3 * ZoneCollision.TileSize, 0);
			kai.Zone = ZonaDoEspaco;
			bool noutraZona = PerguntaDe(aprendiz) is not { Count: > 0 } && avisos.Contains(Linguas.FraseSemNpcAoLado);
			kai.Zone = zonaDoKai;
			kai.Pos = posDoKai;
			_divinoApontado.Remove(aprendiz.Id);
			AfirmarLg("L13e. (354) **A FOLGA DO MENU ABERTO**: o Kaioshin apontado que deu um passo (3 tiles) ainda ensina -- caido, copia, o apontador "
					  + "de outro corpo, a 5 tiles (no X ou so no Y) ou noutra zona, nao",
					  naFolga && caidoNaFolga && copiaNaFolga && deOutro && foraDaFolga && foraNoY && noutraZona,
					  $"na folga {naFolga}; caido {caidoNaFolga}; copia {copiaNaFolga}; de outro {deOutro}; fora {foraDaFolga}; "
					  + $"so no Y {foraNoY}; noutra zona {noutraZona}");

			// o menu do HABITANTE aberto com um Kaioshin colado: quem responde e o habitante (a lista dele, so a nativa)
			DoZero(aluno, 0);
			_divinoApontado[aluno.Id] = (aluno, hab.Id, Jandirus.Core.Npc.Amizade.TipoDoHabitante);
			kai.Pos = aluno.Pos + new Vec2(0, ZoneCollision.TileSize);
			List<string>? doMenuDoHab = PerguntaDe(aluno);
			kai.Pos = posDoKai;
			_divinoApontado.Remove(aluno.Id);
			AfirmarLg("L13f. (354) **O MENU DO HABITANTE E DO HABITANTE**: com um Kaioshin colado, o clique no menu dele responde so a nativa dele",
					  doMenuDoHab is [var unica] && unica == rotSai, Ultimos(doMenuDoHab));

			// (2026-12-10, a critica da revisao do 354) o E com os dois ao lado: o habitante a 1 tile do aluno e um Kaioshin a 1 tile --
			// o apontador mostra o menu do Kaioshin (o `HabitanteAoAlcance` olha o Kaioshin antes do habitante)
			kai.Pos = aluno.Pos + new Vec2(0, ZoneCollision.TileSize);
			var apontadoNoE = HabitanteAoAlcance(aluno);
			kai.Pos = posDoKai;
			AfirmarLg("L13g. (354) **COM OS DOIS AO LADO, O E APONTA O KAIOSHIN**: um Kaioshin e um habitante a 1 tile do aluno -- o menu "
					  + "e o do Kaioshin",
					  apontadoNoE == (kai.Id, Linguas.TipoDoKaioshin, kai.Name), $"{apontadoNoE}");

			// ---- L14) o Kaioshin fala a Galactica (todo mundo entende); o mesmo corpo como habitante comum fala a nativa (embaralhada)
			DoZero(aprendiz, 0);
			string galactica = Ouvido(kai, aprendiz, frase);
			kai.Papel = new Jandirus.Core.Npc.PapelDeNpc(moldeHab, 1);
			string comoHabitante = Ouvido(kai, aprendiz, frase);
			kai.Papel = papelDoKai;
			AfirmarLg("L14. (354) **O KAIOSHIN FALA A GALACTICA**: o Humano que nao sabe nada da lingua Kaioshin le a fala dele inteira -- e o mesmo "
					  + "corpo, como habitante comum, fala a nativa (embaralhada)",
					  galactica == frase && comoHabitante.Length > 0 && comoHabitante != frase, $"Kaioshin: {galactica} | habitante: {comoHabitante}");

			// ---- L15) o habitante: a pergunta, o "nao" (a fala dele na nativa, a narracao legivel), o dia, a licao, as guardas e o ocupado
			DoZero(aluno, 0);
			AfirmarLg("L15a. (354) **O HABITANTE OFERECE A NATIVA DELE**: a pergunta do botao devolve so a lingua saiyajin",
					  PerguntaDe(aluno) is [var soASaiyajin] && soASaiyajin == rotSai, $"{Ultimos(Lista(aluno))} || {Ultimos(avisos)}");

			DoZero(aluno, 0);
			DadoDaLinguaDoNpcDeTeste = 0.99;
			Pedir(aluno, rotSai);
			string recusa = FalaDoNpc(hab), recusaOuvida = Recebeu(aluno, hab);
			bool gravouHoje = _recusaDaLinguaDoNpc.TryGetValue(ChaveDaRecusaDaLingua(aluno.Assinatura, "Saiyan"), out long diaGravado) && diaGravado == Hoje;
			AfirmarLg("L15b. (354) **O DADO NEGA**: karma e reputacao neutros (50%) e o dado em 0,99 -- o habitante recusa com uma das falas, NA NATIVA "
					  + "dele (o Humano a le embaralhada), a narracao diz o resultado sem numero, nada se aprende e o 'nao' fica no dia de hoje",
					  Uma(recusa, Linguas.FalasDaRecusa) && recusaOuvida.Length > 0 && recusaOuvida != recusa
					  && avisos.Contains(string.Format(Linguas.NarracaoDaRecusa, hab.Name, nomeSai)) && !Ensinado(aluno, "Saiyan")
					  && Linguas.Maestria(aluno.Ficha, "Saiyan") < 0.01 && gravouHoje,
					  $"disse: {recusa} | ouviu: {recusaOuvida} | {Ultimos(avisos)} | dia {diaGravado}");

			DoZero(aluno, 0);
			_recusaDaLinguaDoNpc[ChaveDaRecusaDaLingua(aluno.Assinatura, "Saiyan")] = Hoje;
			DadoDaLinguaDoNpcDeTeste = 0;
			Pedir(aluno, rotSai);
			AfirmarLg("L15c. (354) **NO MESMO DIA, A MESMA RESPOSTA**: o 'nao' de hoje e o dado em 0 (que aceitaria) -- ele manda voltar outro dia, e "
					  + "nao ensina",
					  Uma(FalaDoNpc(hab), Linguas.FalasDeOutroDia) && avisos.Contains(string.Format(Linguas.NarracaoDeOutroDia, hab.Name, nomeSai))
					  && !Ensinado(aluno, "Saiyan"), $"{FalaDoNpc(hab)} | {Ultimos(avisos)}");

			DoZero(aluno, 0);
			_recusaDaLinguaDoNpc[ChaveDaRecusaDaLingua(aluno.Assinatura, "Saiyan")] = Hoje - 1;
			DadoDaLinguaDoNpcDeTeste = 0;
			Pedir(aluno, rotSai);
			double licao = Linguas.Maestria(aluno.Ficha, "Saiyan");
			AfirmarLg("L15d. (354) **NO DIA SEGUINTE ELE ENSINA**: o 'nao' de ontem nao vale hoje, e a licao e a de um jogador -- +10% e o 2x pra sempre",
					  NaFaixa(licao) && Ensinado(aluno, "Saiyan") && Uma(FalaDoNpc(hab), Linguas.FalasDoEnsino), $"{licao:0.####} | {FalaDoNpc(hab)}");
			AfirmarLg("L15e. (354) ...com a narracao do resultado, sem numero",
					  avisos.Contains(string.Format(Linguas.NarracaoDoEnsino, hab.Name, nomeSai)), Ultimos(avisos));
			AfirmarLg("L15f. (354) ...e o cartao da aba Stats e avisado na hora (o pacote das linguas)", pacotes.Contains(aluno.Id),
					  string.Join(",", pacotes));

			DoZero(aluno, 0);
			aluno.Ficha.LinguasEnsinadas.Add("Saiyan");
			aluno.Ficha.Linguas["Saiyan"] = Linguas.BonusDoEnsino;
			List<string>? jaEnsinado = PerguntaDe(aluno);
			bool disseJaEnsinado = avisos.Contains(string.Format(Linguas.FraseJaSabe, hab.Name));
			AfirmarLg("L15g. (354) **UMA LICAO POR LINGUA**: quem ja foi ensinado recebe a lista vazia, com o porque",
					  jaEnsinado is { Count: 0 } && disseJaEnsinado, $"{Ultimos(jaEnsinado)} || {Ultimos(avisos)}");
			DoZero(aluno, 0);
			aluno.Ficha.Linguas["Saiyan"] = 1;
			List<string>? jaSabe = PerguntaDe(aluno);
			bool disseJaSabe = avisos.Contains(string.Format(Linguas.FraseJaSabe, hab.Name));
			AfirmarLg("L15h. (354) ...e quem ja sabe a lingua inteira tambem", jaSabe is { Count: 0 } && disseJaSabe, $"{Ultimos(jaSabe)} || {Ultimos(avisos)}");

			DoZero(aluno, 100);
			DadoDaLinguaDoNpcDeTeste = 0;
			Pedir(aluno, rotDeuses);
			AfirmarLg("L15i. (354) o habitante nao ensina a lingua dos Deuses nem a pedido direto (um cliente mexido)",
					  avisos.Contains(string.Format(Linguas.FraseNaoTemEssa, hab.Name)) && Linguas.Maestria(aluno.Ficha, Linguas.DosDeuses) == 0
					  && !Ensinado(aluno, Linguas.DosDeuses), Ultimos(avisos));

			DoZero(aluno, 0);
			aluno.Ficha.KO = true;
			List<string>? doCaido = PerguntaDe(aluno);
			bool caidoOuviu = Disse(avisos, "caído");
			aluno.Ficha.KO = false;
			DoZero(longe, 0);
			List<string>? deLongeLista = PerguntaDe(longe);
			bool longeOuviu = avisos.Contains(Linguas.FraseSemNpcAoLado);
			AfirmarLg("L15j. (354) caido, ninguem te ensina; longe de todos, a pergunta volta vazia com o porque (a pagina nao fica consultando)",
					  doCaido is { Count: 0 } && caidoOuviu && deLongeLista is { Count: 0 } && longeOuviu,
					  $"caido: [{Ultimos(doCaido)}] {caidoOuviu} || longe: [{Ultimos(deLongeLista)}] {longeOuviu}");

			// o NPC OCUPADO: num treino de amizade com outro, num spar da rotina, ou com uma presa (em luta) -- nao ensina e nao grava "nao"
			DoZero(aluno, 0);
			DadoDaLinguaDoNpcDeTeste = 0;
			_treinosDeAmizade[hab.Id] = new TreinoDeAmizade { Jogador = outro, Npc = hab };
			Pedir(aluno, rotSai);
			_treinosDeAmizade.Remove(hab.Id);
			AfirmarLg("L15k. (354) **O NPC EM TREINO COM OUTRO NAO ENSINA**: 'agora nao, estou ocupado' (a guarda do Treinar), sem licao e sem 'nao' gravado",
					  Ocupado(hab) && !Ensinado(aluno, "Saiyan") && !Recusada(aluno, "Saiyan"), $"{FalaDoNpc(hab)} | {Ultimos(avisos)}");

			DoZero(aluno, 0);
			DadoDaLinguaDoNpcDeTeste = 0;
			var rotina = new Jandirus.Core.Ai.Rotina(_rotina, 1, hab.Id);
			rotina.Chamado(outro.Id, 60);
			rotina.Resposta(true);
			bool emSpar = rotina.Afazer == Jandirus.Core.Ai.Afazer.Sparring;
			hab.Rotina = rotina;
			Pedir(aluno, rotSai);
			hab.Rotina = null;
			AfirmarLg("L15l. (354) **O NPC NUM SPAR DA ROTINA NAO ENSINA** (a mesma guarda), sem licao e sem 'nao' gravado",
					  emSpar && Ocupado(hab) && !Ensinado(aluno, "Saiyan") && !Recusada(aluno, "Saiyan"), $"spar {emSpar} | {FalaDoNpc(hab)} | {Ultimos(avisos)}");

			DoZero(aprendiz, 100);
			DadoDaLinguaDoNpcDeTeste = 0;
			papelDoKai.PresaDoRoteiro = aprendiz.Id;
			Pedir(aprendiz, rotKai);
			papelDoKai.PresaDoRoteiro = 0;
			AfirmarLg("L15m. (354) **O KAIOSHIN EM LUTA NAO ENSINA**: com uma presa (o roteiro o manda brigar com quem pede), 'agora nao' -- sem licao",
					  Ocupado(kai) && !Ensinado(aprendiz, "Kai") && !Recusada(aprendiz, "Kai"), $"{FalaDoNpc(kai)} | {Ultimos(avisos)}");

			// ---- L16) a chance: a conta pura (a tabela do `Linguas.ChanceDeEnsinar`), o karma de quem pede e a reputacao com o povo do NPC
			AfirmarLg("L16a. (354) **A CHANCE**: a nativa e 50% no neutro, 80% com karma 100, 65% com a reputacao de heroi e 5% no fundo; a dos "
					  + "Deuses e 0 abaixo do karma 50 (mesmo com a reputacao no teto), 20% no 50, 65% no 100 e 80% no 100 de heroi",
					  Bate(Nat(0, 0), 0.5) && Bate(Nat(100, 0), 0.8) && Bate(Nat(0, 50), 0.65) && Bate(Nat(-100, -50), 0.05)
					  && Deus(49, 200) == 0 && Bate(Deus(50, 0), 0.2) && Bate(Deus(100, 0), 0.65) && Bate(Deus(100, 50), 0.8),
					  $"nativa {Nat(0, 0):0.###}/{Nat(100, 0):0.###}/{Nat(0, 50):0.###}/{Nat(-100, -50):0.###}; deuses {Deus(49, 200):0.###}/"
					  + $"{Deus(50, 0):0.###}/{Deus(100, 0):0.###}/{Deus(100, 50):0.###}");

			DadoDaLinguaDoNpcDeTeste = 0.6;
			DoZero(aluno, 0);
			Pedir(aluno, rotSai);
			bool semKarmaRecusa = !Ensinado(aluno, "Saiyan") && Recusada(aluno, "Saiyan");
			DoZero(aluno, 100);
			Pedir(aluno, rotSai);
			bool comKarmaEnsina = NaFaixa(Linguas.Maestria(aluno.Ficha, "Saiyan"));
			AfirmarLg("L16b. (354) **O KARMA DE QUEM PEDE CONTA**: com o dado em 0,6, o neutro (50%) ouve nao, e o de karma 100 (80%) aprende",
					  semKarmaRecusa && comKarmaEnsina, $"o neutro ouviu nao {semKarmaRecusa}; o de karma 100 aprendeu {comKarmaEnsina}");

			// a reputacao e a do planeta NATAL do NPC: o professor nasceu em Vegeta e esta em Namek (o lugar onde ele esta nao conta)
			hab.Berco = new Berco { Planeta = "Vegeta", Natal = "Vegeta" };
			DadoDaLinguaDoNpcDeTeste = 0.6;
			DoZero(aluno, 0);
			DarReputacao("Vegeta", aluno, 200);
			Pedir(aluno, rotSai);
			bool peloBerco = Ensinado(aluno, "Saiyan");
			DoZero(aluno, 0);
			DarReputacao("Vegeta", aluno, 0);
			DarReputacao(ondeEsta, aluno, 200);
			Pedir(aluno, rotSai);
			bool peloLugar = Ensinado(aluno, "Saiyan"), recusouNoLugar = Recusada(aluno, "Saiyan");
			DarReputacao(ondeEsta, aluno, 0);
			hab.Berco = bercoDoHab;
			AfirmarLg("L16c. (354) **A REPUTACAO E A DO PLANETA NATAL DELE**: dado 0,6 e karma neutro -- a conta heroi em Vegeta (onde ele nasceu) "
					  + "aprende, e a heroi em Namek (onde ele esta) nao",
					  peloBerco && !peloLugar && recusouNoLugar, $"pelo berco {peloBerco}; pelo lugar {peloLugar}; recusou {recusouNoLugar}");

			// a varredura: karma e reputacao alem dos extremos -- a dos Deuses e sempre MAIS DIFICIL que a nativa, e zero so abaixo do karma 50
			int furos = 0;
			string primeiroFuro = "";
			for (int ka = -150; ka <= 150; ka += 5)
				for (int re = -300; re <= 300; re += 5)
				{
					double n = Nat(ka, re), d = Deus(ka, re);
					bool semKarma = Math.Clamp(ka, Jandirus.Core.Social.Karma.Piso, Jandirus.Core.Social.Karma.Teto) < Linguas.KarmaDaLinguaDosDeuses;
					if (n is >= 0 and <= 1 && d is >= 0 and <= 1 && d < n && (d == 0) == semKarma) continue;
					if (furos++ == 0) primeiroFuro = $"karma {ka}, reputacao {re}: nativa {n:0.###}, deuses {d:0.###}";
				}
			AfirmarLg("L16d. (354) **A LINGUA DOS DEUSES E SEMPRE MAIS DIFICIL QUE A NATIVA**: karma -150 a 150 x reputacao -300 a 300 -- a dos "
					  + "Deuses fica abaixo da nativa em todo ponto, e e zero so abaixo do karma 50",
					  furos == 0, $"{furos} furo(s); o primeiro: {primeiroFuro}");

			// ---- L17) o Kaioshin: a dele e a dos Deuses; a dos Deuses so com o coracao puro (a recusa e de pureza); a licao que a completa liga a marca
			DoZero(aprendiz, 0);
			AfirmarLg("L17a. (354) **O KAIOSHIN OFERECE A LINGUA DELE E A DOS DEUSES**",
					  PerguntaDe(aprendiz) is [var primeira, var segunda] && primeira == rotKai && segunda == rotDeuses, Ultimos(Lista(aprendiz)));

			DoZero(aprendiz, Linguas.KarmaDaLinguaDosDeuses - 1);
			DadoDaLinguaDoNpcDeTeste = 0;
			Pedir(aprendiz, rotDeuses);
			string pureza = FalaDoNpc(kai);
			AfirmarLg("L17b. (354) **A LINGUA DOS DEUSES PEDE UM CORACAO PURO**: com karma 49 nem o dado em 0 a arranca -- ele fala de pureza, NA "
					  + "GALACTICA (o Humano le inteira), sem numero, e a narracao diz o resultado",
					  Uma(pureza, Linguas.FalasDaPurezaQueFalta) && Recebeu(aprendiz, kai) == pureza
					  && Linguas.Maestria(aprendiz.Ficha, Linguas.DosDeuses) == 0
					  && avisos.Contains(string.Format(Linguas.NarracaoDaRecusa, kai.Name, nomeDeuses)), $"{pureza} | {Ultimos(avisos)}");

			DoZero(aprendiz, 100);
			DadoDaLinguaDoNpcDeTeste = 0.5;
			Pedir(aprendiz, rotDeuses);
			AfirmarLg("L17c. (354) **COM KARMA ALTO O KAIOSHIN AJUDA**: karma 100 (65%) e o dado em 0,5 -- ele ensina a dos Deuses, +10%",
					  NaFaixa(Linguas.Maestria(aprendiz.Ficha, Linguas.DosDeuses)) && Ensinado(aprendiz, Linguas.DosDeuses)
					  && Uma(FalaDoNpc(kai), Linguas.FalasDoEnsinoDosDeuses) && !aprendiz.Ficha.godtongue, $"{FalaDoNpc(kai)} | {Ultimos(avisos)}");

			DoZero(aprendiz, 0);
			DadoDaLinguaDoNpcDeTeste = 0;
			Pedir(aprendiz, rotKai);
			AfirmarLg("L17d. (354) ...e a nativa dele (a lingua Kaioshin), pela chance da nativa",
					  NaFaixa(Linguas.Maestria(aprendiz.Ficha, "Kai")) && Ensinado(aprendiz, "Kai") && Uma(FalaDoNpc(kai), Linguas.FalasDoEnsino),
					  $"{FalaDoNpc(kai)} | {Ultimos(avisos)}");

			DoZero(aprendiz, 100);
			aprendiz.Ficha.Linguas[Linguas.DosDeuses] = 0.95;
			DadoDaLinguaDoNpcDeTeste = 0.5;
			Pedir(aprendiz, rotDeuses);
			AfirmarLg("L17e. (354) **A LICAO QUE COMPLETA A LINGUA DOS DEUSES LIGA A MARCA** do Super Shenron (o pedido 306), com a frase de quem aprende",
					  aprendiz.Ficha.godtongue && avisos.Contains(Jandirus.Core.Magic.LinguaDosDeuses.FraseAoAprender), Ultimos(avisos));

			// ---- L18) as falas: nenhuma diz numero, karma ou reputacao, a recusa tem varias -- e toda frase nova tem ingles
			string[] falas = [.. Linguas.FalasDaRecusa, .. Linguas.FalasDaPurezaQueFalta, .. Linguas.FalasDeOutroDia, .. Linguas.FalasDoEnsino,
							  .. Linguas.FalasDoEnsinoDosDeuses];
			string[] narracoes = [string.Format(Linguas.NarracaoDaRecusa, "Shin", nomeDeuses), string.Format(Linguas.NarracaoDeOutroDia, "Shin", nomeKai),
								  string.Format(Linguas.NarracaoDoEnsino, "Shin", nomeSai)];
			List<string> diretas = [.. falas.Concat(narracoes).Where(t => t.Any(char.IsDigit) || t.Contains("karma", StringComparison.OrdinalIgnoreCase)
									|| t.Contains("reputa", StringComparison.OrdinalIgnoreCase))];
			AfirmarLg("L18a. (354) **NENHUMA FALA DIZ O KARMA**: sem numero, sem 'karma', sem 'reputacao' -- e a recusa tem varias (3 ou mais de cada)",
					  diretas.Count == 0 && Linguas.FalasDaRecusa.Length >= 3 && Linguas.FalasDaPurezaQueFalta.Length >= 3, string.Join(" | ", diretas));
			var ingles = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
			string[] textos = [.. falas, .. narracoes, Linguas.RotuloAprender, Linguas.AprenderComONpc.Dica, Linguas.FraseSemNpcAoLado,
							   string.Format(Linguas.FraseJaSabe, "Shin"), string.Format(Linguas.FraseNaoTemEssa, "Shin")];
			List<string> semIngles = [.. textos.Where(pt => ingles.Traduzir(pt) is var en && (en == pt || ingles.ParecePortugues(en)))];
			AfirmarLg("L18b. (354) **AS FRASES NOVAS TEM INGLES** (`lingua-en.json`): as falas do NPC, as narracoes, o botao, a dica e os avisos",
					  semIngles.Count == 0, string.Join(" | ", semIngles));
		}
		finally
		{
			EscutaDeEscolhas = escolhasDeAntes;
			EscutaDeEntregas = entregasDeAntes;
			EscutaDeFalas = faladasDeAntes;
			EscutaDoPacoteDasLinguas = null;
			DiaDaLinguaDeTeste = null;
			DadoDaLinguaDoNpcDeTeste = null;
			_treinosDeAmizade.Remove(hab.Id);
			hab.Rotina = null;
			hab.Berco = bercoDoHab;
			papelDoKai.PresaDoRoteiro = 0;
			kai.Papel = papelDoKai;
			kai.DonoDoClone = 0;
			kai.CerebroDaPosse = null;
			kai.Ficha.KO = kai.Ficha.dead = aluno.Ficha.KO = false;
			kai.Pos = posDoKai;
			foreach (ServerPlayer p in gente)
			{
				foreach (string l in ensinaveis) _recusaDaLinguaDoNpc.Remove(ChaveDaRecusaDaLingua(p.Assinatura, l));
				foreach (Dictionary<string, double> livro in _reputacao.Values) livro.Remove(p.Conta);
				_divinoApontado.Remove(p.Id);
			}
			foreach (string planeta in planetasDaBancada)
				if (_reputacao.TryGetValue(planeta, out Dictionary<string, double>? vazio) && vazio.Count == 0) _reputacao.Remove(planeta);
			foreach (int id in npcs) _ultimaFala.Remove(id);
		}
	}
}
