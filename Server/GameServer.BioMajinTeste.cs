using System.Text.Json;
using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Races;
using Jandirus.Core.Stats;
using Jandirus.Core.Verbos;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// (2026-10-24) A FAMILIA 4c DA `--bioteste` -- O BIO COM SANGUE MAJIN TEM AS DUAS ABSORCOES (`GameServer.BioMajin.cs`). Num arquivo
/// proprio pra nao inchar a `GameServer.BioTeste.cs`; quem a chama e o `RodarBancadaDoBio`. As afirmacoes tem codigo ("4c3." ...): e por
/// ele que a contraprova por mutacao do ciclo acha cada uma.
///
/// Os botoes entram pelo funil de producao (`UsarHabilidade`), como o cliente os manda; quem ve cada botao e a tabela
/// (`RequisitosDosVerbos`), perguntada com a posse de servidor -- a mesma pergunta da `--verbsteste`.
/// </summary>
public partial class GameServer
{
	/// <summary>O canto da familia 4c, longe dos laboratorios das outras (o `PalcoDoSangue` e o ultimo, em 2240).</summary>
	private static readonly Vec2 PalcoDoBioMajin = new(2560, 0);

	/// <summary>Entre um corpo da familia e o seguinte: bem fora do raio da absorcao (`RaioDaAbsorcao`), pra ninguem pegar o caido alheio.</summary>
	private const float VaoDaFamilia4c = 6 * ZoneCollision.TileSize;

	private void MedirAsDuasAbsorcoesDoBioMajin(Checagem Checa, ServerPlayer host, List<ServerPlayer> forjados)
	{
		GD.Print("--- 4c. O BIO COM SANGUE MAJIN: AS DUAS ABSORCOES (2026-10-24) ---");
		VerbDeclarado? doSelo = RequisitosDosVerbos.Linha("hab:absorver_majin");
		VerbDeclarado? doBio = RequisitosDosVerbos.Linha("hab:absorver");
		if (doSelo == null || doBio == null) { Checa("PRECONDICAO: a tabela tem as linhas do Absorver e do Absorver como Majin", false); return; }

		// UM CORPO DA FAMILIA, cada um no seu canto. O bio e o da escada: saiu de um tanque e esta no primeiro degrau (o
		// `ContarAbsorcaoDoBio` so conta a partir dele), com o sangue pedido.
		int fila = 0;
		ServerPlayer? CorpoDa4c(string raca, string nome, bool sabeBuuAbsorb, params string[] sangue)
		{
			ServerPlayer? c = ForjarCorpo(host, raca, nome, forjados, PalcoDoBioMajin + new Vec2(0, VaoDaFamilia4c * fila++));
			if (c == null) return null;
			c.Ficha.BP = 1_000_000;   // (2026-12-09, o pedido 343) o poder base de quem aperta: a vitima de 100 mil fica bem dentro do teto de 3x do Majin
			if (BioAndroids.EhBio(raca))
			{
				c.Ficha.bio_lab_born = true;
				c.Ficha.bio_stage = BioAndroids.Imperfeito;
				c.Ficha.bio_racas_dna = [.. sangue];
			}
			if (sabeBuuAbsorb)
			{
				// (a arvore do Majin so vende Buu Absorb pro sangue Majin; aqui ela ja foi comprada)
				c.Livro = new Jandirus.Core.Skills.SkillBook();
				c.Livro.Dar(AbsorcaoMajin.Skill);
			}
			return c;
		}

		// A REGUA DAS DUAS ABSORCOES: um NPC caido ao lado de quem aperta, o botao pelo funil de producao, e o que aconteceu -- abriu a
		// EXECUCAO do bio (bebe) ou SELOU (mais um registro dentro dele).
		(bool Bebe, bool Selou, List<string> Falas) ApertarNa4c(ServerPlayer quem, string botao, double bpDaVitima = 100_000)
		{
			ServerPlayer? vitima = NascerNpc("cidadao", quem.Zone, quem.Pos + new Vec2(8, 0), ++_lugarDaBancadaDeBio);
			if (vitima == null) return (false, false, new List<string> { "(o caido nao nasceu)" });
			forjados.Add(vitima);
			vitima.Ficha.BP = bpDaVitima;   // (os 10% do selo e a media do bio saem dele: com o BP do cidadao, o piso do DM podia dar zero)
			vitima.Ficha.KO = true;
			quem.AlvoId = vitima.Id;
			_prontoAbsorver.Remove(quem.Id);
			int antes = AbsorvidosPor(quem.Id).Count;
			List<string> falas = Ouvir(() => UsarHabilidade(quem, botao));
			return (_execucoesDoBio.ContainsKey(quem.Id), AbsorvidosPor(quem.Id).Count > antes, falas);
		}

		// A EXECUCAO ATE O FIM: o relogio anda os 5 s e o tique de producao a consuma. Devolve se ela se consumou.
		bool BeberAteOFim(ServerPlayer quem)
		{
			AdiantoDoRelogioDeTeste += (long)(BioAndroids.SegundosDaExecucao * 1000) + 50;
			TickDasExecucoesDoBio();
			return !_execucoesDoBio.ContainsKey(quem.Id);
		}

		// O SELO DESFEITO: a regua seguinte parte do zero -- ninguem dentro, sem o poder emprestado, sem execucao, sem recarga e sem
		// digestao (o pedido 343).
		void DesfazerOSelo(ServerPlayer quem)
		{
			_execucoesDoBio.Remove(quem.Id);
			CuspirTodosDoMajin(quem.Id, "");
			quem.Ficha.majin_absorb_bp = 0;
			quem.Ficha.majin_digestao_ate = 0;
			_prontoAbsorver.Remove(quem.Id);
		}

		bool VeNa4c(VerbDeclarado linha, ServerPlayer quem) => linha.Requisito.Atende(PosseDe(quem));

		ServerPlayer? bioMajin = CorpoDa4c(BioAndroids.Raca, "Bio de Sangue Majin", true, "Majin");
		ServerPlayer? bioComum = CorpoDa4c(BioAndroids.Raca, "Bio sem Sangue Majin", false, "Saiyan");
		ServerPlayer? majin = CorpoDa4c("Majin", "Majin de Verdade", true);
		ServerPlayer? larva = CorpoDa4c(BioAndroids.Raca, "Larva de Sangue Majin", true, "Majin");
		ServerPlayer? velho = CorpoDa4c(BioAndroids.Raca, "Bio Velho de Sangue Majin", true, "Majin");
		if (bioMajin == null || bioComum == null || majin == null || larva == null || velho == null)
		{ Checa("PRECONDICAO: os cinco corpos da familia 4c nasceram", false); return; }
		larva.Ficha.bio_stage = BioAndroids.Larva;

		// ---- quem ve qual botao ----
		Checa("4c1. O BOTAO NOVO: o bio de sangue Majin que sabe Buu Absorb ve o Absorver E o Absorver como Majin -- o bio sem o sangue e o "
			  + "Majin de verdade (que sela pelo Absorver) nao veem o segundo",
			  VeNa4c(doBio, bioMajin) && VeNa4c(doSelo, bioMajin) && VeNa4c(doBio, bioComum) && !VeNa4c(doSelo, bioComum)
			  && VeNa4c(doBio, majin) && !VeNa4c(doSelo, majin),
			  $"bioMajin {VeNa4c(doBio, bioMajin)}/{VeNa4c(doSelo, bioMajin)}, bioComum {VeNa4c(doBio, bioComum)}/{VeNa4c(doSelo, bioComum)}, "
			  + $"majin {VeNa4c(doBio, majin)}/{VeNa4c(doSelo, majin)}");
		Checa("4c2. (premissa) o sangue Majin faz dele corpo de Majin -- se desfaz em vez de morrer --, e ISSO NAO MUDA: o dono separou so os botoes",
			  CorpoDeMajin(bioMajin) && !CorpoDeMajin(bioComum));

		// ---- O CONSERTO: o Absorver do bio de sangue Majin BEBE, e a escada anda ----
		bioMajin.Ficha.bio_passos = 0;
		var bebeu = ApertarNa4c(bioMajin, "absorver");
		bool consumou = bebeu.Bebe && BeberAteOFim(bioMajin);
		Checa("4c3. **O BIO COM SANGUE MAJIN BEBE PELO ABSORVER** (o dono: *\"so consegue absorver igual um majin ... ai n consegue evoluir\"*): "
			  + "abre a execucao, nao sela ninguem, e no fim a escada ANDA (um NPC vale um quinto de marco)",
			  bebeu.Bebe && !bebeu.Selou && consumou && Math.Abs(bioMajin.Ficha.bio_passos - BioAndroids.PassoDoNpc) < 1e-9,
			  $"bebe={bebeu.Bebe} selou={bebeu.Selou} consumou={consumou} passos={bioMajin.Ficha.bio_passos} | {Ultimos(bebeu.Falas)}");
		DesfazerOSelo(bioMajin);

		BioMajinSelaPeloAbsorverDeTeste = true;
		try
		{
			var comODefeito = ApertarNa4c(bioMajin, "absorver");
			Checa("4c3x. (defeito injetado: o Absorver do bio com sangue Majin volta a selar, como da v0.3.0 a v0.4.4) a mesma regua REPROVA -- "
				  + "ele sela e nao bebe",
				  !comODefeito.Bebe && comODefeito.Selou, Ultimos(comODefeito.Falas));
		}
		finally { BioMajinSelaPeloAbsorverDeTeste = false; DesfazerOSelo(bioMajin); }

		// ---- o botao novo SELA ----
		double passosAntes = bioMajin.Ficha.bio_passos;
		var selou = ApertarNa4c(bioMajin, "absorver_majin");
		Checa("4c4. **O ABSORVER COMO MAJIN SELA**, pelas portas do Majin: o caido vai pra dentro dele (o NPC inteiro, com o poder emprestado), "
			  + "sem execucao -- e a escada NAO anda",
			  selou.Selou && !selou.Bebe && bioMajin.Ficha.majin_absorb_bp > 0 && bioMajin.Ficha.bio_passos == passosAntes,
			  $"selou={selou.Selou} bebe={selou.Bebe} emprestado={bioMajin.Ficha.majin_absorb_bp:0} passos {passosAntes} -> {bioMajin.Ficha.bio_passos} "
			  + $"| {Ultimos(selou.Falas)}");
		Checa("4c4b. (os pedidos 334 e 343) ...e o selo NAO LIGA A MEDIA do absorvido no bio: o que ele ja absorveu pela regra de antes fica "
			  + "SOMADO, e a media o anularia",
			  !bioMajin.Ficha.AbsorbDeterminesBP, $"AbsorbDeterminesBP {bioMajin.Ficha.AbsorbDeterminesBP}");

		// (2026-12-09, os pedidos 343 e 348) A DIGESTAO DO NPC VALE PRO SELO do sangue Majin: o 4c4 devorou o cidadao de 100 mil (0,1x o
		// poder base dele: 6 min) -- outro NPC espera; e o Absorver do bio (a execucao) nao espera nada
		bool digerindo = bioMajin.Ficha.majin_digestao_ate > NowMs();
		var naDigestao = ApertarNa4c(bioMajin, "absorver_majin");
		Checa("4c4c. (o pedido 343) **DIGERINDO, O SELO ESPERA**: logo depois de devorar o cidadao, o Absorver como Majin num outro NPC caido e "
			  + "recusado -- ninguem dentro, sem execucao, e ele le que ainda digere",
			  digerindo && !naDigestao.Selou && !naDigestao.Bebe && Disse(naDigestao.Falas, "digerindo"),
			  $"digerindo {digerindo}; selou={naDigestao.Selou} bebe={naDigestao.Bebe} | {Ultimos(naDigestao.Falas)}");
		if (_players.TryGetValue(bioMajin.AlvoId, out ServerPlayer? recusadoNaDigestao)) recusadoNaDigestao.Ficha.KO = false;   // so o novo e alvo
		var bebeDigerindo = ApertarNa4c(bioMajin, "absorver");
		bool consumouDigerindo = bebeDigerindo.Bebe && BeberAteOFim(bioMajin);
		Checa("4c4d. (o pedido 348) ...E O ABSORVER DO BIO NAO ESPERA A DIGESTAO: a execucao abre e se consuma com o corpo ainda digerindo o NPC "
			  + "do selo -- a espera e so da absorcao do Majin (o dono: *\"So pro Majin\"*)",
			  bebeDigerindo.Bebe && consumouDigerindo, $"bebe={bebeDigerindo.Bebe} consumou={consumouDigerindo} | {Ultimos(bebeDigerindo.Falas)}");
		bioMajin.Ficha.bio_passos = passosAntes;
		DesfazerOSelo(bioMajin);

		// (2026-12-09, os pedidos 343 e 348) O TETO DE 3X E SO DO SELO: o bio de 1 milhao bebe um caido de 5 milhoes pelo Absorver (a
		// execucao nao tem teto), e o Absorver como Majin num caido desses escapa
		var bebeOForte = ApertarNa4c(bioMajin, "absorver", 5_000_000);
		bool consumouOForte = bebeOForte.Bebe && BeberAteOFim(bioMajin);
		Checa("4c4e. (o pedido 348) **O ABSORVER DO BIO NAO TEM TETO**: o bio de 1 milhao bebe ate o fim um caido de 5 milhoes (5x o poder base "
			  + "dele) -- o teto de 3x e so da absorcao do Majin",
			  bebeOForte.Bebe && consumouOForte, $"bebe={bebeOForte.Bebe} consumou={consumouOForte} | {Ultimos(bebeOForte.Falas)}");
		bioMajin.Ficha.bio_passos = passosAntes;
		DesfazerOSelo(bioMajin);
		var seloNoForte = ApertarNa4c(bioMajin, "absorver_majin", 5_000_000);
		Checa("4c4f. (o pedido 343) ...E O SELO NUM CAIDO DE 5X ESCAPA: com mais de 3x o poder base do bio, ele escapa sozinho -- ninguem "
			  + "dentro, sem execucao e sem poder emprestado",
			  !seloNoForte.Selou && !seloNoForte.Bebe && Disse(seloNoForte.Falas, "escapa sozinho") && bioMajin.Ficha.majin_absorb_bp == 0,
			  $"selou={seloNoForte.Selou} bebe={seloNoForte.Bebe} emprestado={bioMajin.Ficha.majin_absorb_bp:0} | {Ultimos(seloNoForte.Falas)}");
		if (_players.TryGetValue(bioMajin.AlvoId, out ServerPlayer? escapouDoSelo)) escapouDoSelo.Ficha.KO = false;
		DesfazerOSelo(bioMajin);

		// ---- o botao novo e SO do bio com sangue Majin ----
		var semSangue = ApertarNa4c(bioComum, "absorver_majin");
		Checa("4c5. O BIO SEM SANGUE MAJIN que aperta o Absorver como Majin por fora do menu ouve a recusa -- e nao sela nem bebe",
			  !semSangue.Selou && !semSangue.Bebe && Disse(semSangue.Falas, RecusaDoAbsorverComoMajin), Ultimos(semSangue.Falas));
		DesfazerOSelo(bioComum);
		var doMajin = ApertarNa4c(majin, "absorver_majin");
		Checa("4c6. O MAJIN DE VERDADE nao sela pelo botao do bio (o dele e o Absorver): a mesma recusa, e ninguem dentro",
			  !doMajin.Selou && Disse(doMajin.Falas, RecusaDoAbsorverComoMajin), Ultimos(doMajin.Falas));
		DesfazerOSelo(majin);
		AbsorverComoMajinSemSangueDeTeste = true;
		try
		{
			var comODefeito = ApertarNa4c(majin, "absorver_majin");
			Checa("4c6x. (defeito injetado: o botao novo nao confere o sangue) a mesma regua REPROVA -- o Majin sela por ele",
				  comODefeito.Selou && !Disse(comODefeito.Falas, RecusaDoAbsorverComoMajin), Ultimos(comODefeito.Falas));
		}
		finally { AbsorverComoMajinSemSangueDeTeste = false; DesfazerOSelo(majin); }

		var peloAbsorver = ApertarNa4c(majin, "absorver");
		Checa("4c7. O MAJIN CONTINUA SELANDO PELO ABSORVER, como hoje: o caido vai pra dentro, sem execucao",
			  peloAbsorver.Selou && !peloAbsorver.Bebe, Ultimos(peloAbsorver.Falas));
		DesfazerOSelo(majin);

		// ---- a larva nao absorve, nem selando ----
		var daLarva = ApertarNa4c(larva, "absorver_majin");
		Checa("4c8. A LARVA de sangue Majin nao sela pelo botao novo (o dono: *\"A forma de barata do bio androide n consegue absorver\"*): "
			  + "a frase da carapaca, e ninguem dentro",
			  BioAndroids.EmLarva(larva.Ficha) && !daLarva.Selou && Disse(daLarva.Falas, "carapaça larval"), Ultimos(daLarva.Falas));
		DesfazerOSelo(larva);
		LarvaSelaComoMajinDeTeste = true;
		try
		{
			var comODefeito = ApertarNa4c(larva, "absorver_majin");
			Checa("4c8x. (defeito injetado: a larva sela pelo botao novo) a mesma regua REPROVA", comODefeito.Selou, Ultimos(comODefeito.Falas));
		}
		finally { LarvaSelaComoMajinDeTeste = false; DesfazerOSelo(larva); }

		// ---- O BIO VELHO: o personagem de antes do conserto, pelo save e pelo login ----
		// O que o defeito podia ter deixado escrito: o selo liga o `AbsorbDeterminesBP` em toda tentativa (com o `AbsorbBP` em zero), e o
		// servidor que caiu com alguem selado gravou o poder emprestado. A ficha vai pelo caminho do save (a copia sem os buffs, o JSON) e
		// volta pelo passo do login que toca no que o selo deixa (`AcordarSemAbsorcao`, no `Entrar`).
		velho.Ficha.AbsorbDeterminesBP = true;
		velho.Ficha.AbsorbBP = 0;
		velho.Ficha.majin_absorb_bp = 12_345;
		var opcoes = new JsonSerializerOptions { IncludeFields = true };
		Fighter? doDisco = JsonSerializer.Deserialize<Fighter>(JsonSerializer.Serialize(FichaSemOsBuffs(velho), opcoes), opcoes);
		if (doDisco == null) { Checa("PRECONDICAO: a ficha do bio velho voltou do disco", false); return; }
		velho.Ficha = doDisco;
		PrepararCombate(velho, null);
		List<string> doLogin = Ouvir(() => AcordarSemAbsorcao(velho));
		Checa("4c9. (premissa) O BIO VELHO volta do save com o sangue Majin, e o login zera o poder emprestado e DESLIGA A MEDIA que o selo "
			  + "ligou (o pedido 334: o absorvido do bio entra somado)",
			  SangueDoBio.Carrega(velho.Ficha, "Majin") && !velho.Ficha.AbsorbDeterminesBP && velho.Ficha.majin_absorb_bp == 0
			  && velho.Ficha.bio_stage == BioAndroids.Imperfeito,
			  $"sangue {SangueDoBio.Texto(velho.Ficha)}, emprestado {velho.Ficha.majin_absorb_bp}, degrau {velho.Ficha.bio_stage}");
		Checa("4c9b. (o pedido 334) ...e SEM o recado da recontagem: com a media ligada pelo selo e nada absorvido, nao havia o que "
			  + "recontar",
			  !Disse(doLogin, "a absorção do Bio mudou") && velho.Ficha.AbsorbBP == 0, Ultimos(doLogin));
		velho.Ficha.bio_passos = 0;
		var doVelho = ApertarNa4c(velho, "absorver");
		bool consumouVelho = doVelho.Bebe && BeberAteOFim(velho);
		Checa("4c10. **O BIO VELHO JA BEBE PELO ABSORVER** ao entrar, sem passo de conserto nenhum: a escada anda, e o `AbsorbBP` "
			  + "continua em ZERO (o pedido 343: a absorcao do Bio nao da poder)",
			  doVelho.Bebe && !doVelho.Selou && consumouVelho && Math.Abs(velho.Ficha.bio_passos - BioAndroids.PassoDoNpc) < 1e-9
			  && velho.Ficha.AbsorbBP == 0,
			  $"bebe={doVelho.Bebe} selou={doVelho.Selou} consumou={consumouVelho} passos={velho.Ficha.bio_passos} AbsorbBP={velho.Ficha.AbsorbBP:0} "
			  + $"| {Ultimos(doVelho.Falas)}");
		DesfazerOSelo(velho);
	}
}
