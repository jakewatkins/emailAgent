import argparse
import json
import logging
import re
import sys
from collections import defaultdict
from datetime import datetime
from email.utils import parseaddr
from pathlib import Path

from bs4 import BeautifulSoup
from openai import OpenAI

# --- configuration -----------------------------------------------------------

EMAIL_FILES = [
    "/Users/jakewatkins/temp/jakewatkinsgmailcom-20260527123111.json",
    "/Users/jakewatkins/temp/jakewguerillaprogrammercom-20260527123204.json",
    "/Users/jakewatkins/temp/RunsInCirclesScreamingmsncom-20260527123239.json",
]

DATA_DIR = Path("/Users/jakewatkins/source/projects/emailAgent/data")
SCRIPT_DIR = Path(__file__).parent
PROGRESS_FILE = SCRIPT_DIR / "classifier_progress.jsonl"

VALID_CATEGORIES = {"spam", "shopping", "news", "personal", "recruiting"}
ALL_CATEGORIES = VALID_CATEGORIES | {"other"}

LLM_BASE_URL = "http://lanevo.local:9080/v1"
LLM_MODEL = "gemma-4-26b-a4b-it-UD-MLX-4bit"

PROMPT_TEMPLATE = (
    "Classify the following email into exactly one category. "
    "Respond with ONLY a single word from this list: [spam, shopping, news, personal, recruiting, other].\n"
    "\n"
    "Category definitions:\n"
    "- spam: unsolicited bulk email, phishing attempts, or unwanted promotions\n"
    "- shopping: purchase confirmations, shipping updates, deals, sales, or marketing from retail or e-commerce companies\n"
    "- news: newsletters or digests from news organizations, media outlets, blogs, or content publishers\n"
    "- personal: email from a real individual you know — friends, family, or colleagues; NOT automated emails from companies or services\n"
    "- recruiting: job offers, recruiter outreach, LinkedIn job alerts, or hiring-related emails\n"
    "- other: automated service notifications (security codes, account alerts, social media activity, billing, shipping, tech alerts), "
    "or anything that does not clearly fit the above categories\n"
    "\n"
    "Email Subject: {subject}\n"
    "Email content: {body}"
)

# -----------------------------------------------------------------------------

log_file = SCRIPT_DIR / f"classifier_{datetime.now().strftime('%Y%m%d_%H%M%S')}.log"
logging.basicConfig(
    level=logging.DEBUG,
    format="%(asctime)s %(levelname)-8s %(message)s",
    handlers=[
        logging.StreamHandler(sys.stdout),
        logging.FileHandler(log_file, encoding="utf-8"),
    ],
)
log = logging.getLogger(__name__)

client = OpenAI(base_url=LLM_BASE_URL, api_key="ollama")


# --- helpers -----------------------------------------------------------------

def extract_address(from_field: str) -> str:
    _, addr = parseaddr(from_field)
    if addr:
        return addr.lower().strip()
    match = re.search(r"[\w._%+\-]+@[\w.\-]+\.[a-z]{2,}", from_field, re.IGNORECASE)
    return match.group(0).lower() if match else from_field.lower().strip()


def strip_html(body: str) -> str:
    try:
        return BeautifulSoup(body, "lxml").get_text(separator=" ")
    except Exception:
        return body


def classify_with_llm(subject: str, body: str) -> str:
    plain_body = strip_html(body)[:4000]
    prompt = PROMPT_TEMPLATE.format(subject=subject, body=plain_body)
    log.debug("LLM request  subject=%r  body_len=%d", subject, len(plain_body))
    try:
        response = client.chat.completions.create(
            model=LLM_MODEL,
            messages=[{"role": "user", "content": prompt}],
            max_tokens=10,
            temperature=0,
        )
        raw = response.choices[0].message.content.strip().lower()
        word = raw.split()[0] if raw else ""
        category = word if word in VALID_CATEGORIES else "other"
        log.debug("LLM response raw=%r  resolved=%s", raw, category)
        return category
    except Exception as e:
        log.error("LLM call failed: %s", e, exc_info=True)
        return "other"


def load_progress() -> tuple[dict, set]:
    """Read the progress JSONL and rebuild address_data + the set of processed email IDs."""
    address_data: dict[str, dict] = defaultdict(lambda: {"count": 0, "classifications": set()})
    processed_ids: set[str] = set()

    if not PROGRESS_FILE.exists():
        return address_data, processed_ids

    with open(PROGRESS_FILE, encoding="utf-8") as f:
        for line in f:
            line = line.strip()
            if not line:
                continue
            entry = json.loads(line)
            processed_ids.add(entry["id"])
            addr = entry["address"]
            address_data[addr]["count"] += 1
            address_data[addr]["classifications"].add(entry["category"])

    log.info("Loaded checkpoint: %d emails already processed", len(processed_ids))
    return address_data, processed_ids


def append_progress(email_id: str, address: str, category: str) -> None:
    with open(PROGRESS_FILE, "a", encoding="utf-8") as f:
        f.write(json.dumps({"id": email_id, "address": address, "category": category}) + "\n")


def resolve_and_write(address_data: dict) -> None:
    """Generate the category .txt files and emailAddressData.csv from address_data."""
    DATA_DIR.mkdir(parents=True, exist_ok=True)

    resolved: dict[str, dict] = {}
    for address, data in address_data.items():
        classifications = data["classifications"]
        real_categories = classifications - {"other"}
        if len(real_categories) == 1 and "other" not in classifications:
            final_category = next(iter(real_categories))
        else:
            final_category = "other"

        resolved[address] = {
            "count": data["count"],
            "classifications": sorted(classifications),
            "final_category": final_category,
        }

    category_addresses: dict[str, list] = defaultdict(list)
    for address, data in resolved.items():
        category_addresses[data["final_category"]].append(address)

    for category in ALL_CATEGORIES:
        out_path = DATA_DIR / f"{category}.txt"
        addresses = sorted(category_addresses.get(category, []))
        with open(out_path, "w", encoding="utf-8") as f:
            f.write("\n".join(addresses))
            if addresses:
                f.write("\n")
        log.info("Wrote %4d addresses to %s", len(addresses), out_path.name)

    csv_path = DATA_DIR / "emailAddressData.csv"
    with open(csv_path, "w", encoding="utf-8") as f:
        for address, data in sorted(resolved.items()):
            classifications_str = "|".join(data["classifications"])
            f.write(f"{address}, {data['count']}, {classifications_str}\n")
    log.info("Wrote %s", csv_path)


# --- entry points ------------------------------------------------------------

def run_classify():
    log.info("LLM endpoint: %s", LLM_BASE_URL)
    log.info("LLM model:    %s", LLM_MODEL)
    log.info("Progress file: %s", PROGRESS_FILE)
    log.info("Log file: %s", log_file)

    address_data, processed_ids = load_progress()
    resuming = len(processed_ids) > 0
    if resuming:
        log.info("Resuming — skipping %d already-processed emails", len(processed_ids))

    total_new = 0
    for file_path in EMAIL_FILES:
        path = Path(file_path)
        if not path.exists():
            log.warning("File not found, skipping: %s", file_path)
            continue

        with open(path, encoding="utf-8") as f:
            emails = json.load(f)

        skipped = sum(1 for e in emails if e.get("id") in processed_ids)
        log.info("Processing %s (%d emails, %d already done)", path.name, len(emails), skipped)

        for i, email in enumerate(emails, 1):
            email_id = email.get("id", "")
            if email_id in processed_ids:
                continue

            address = extract_address(email.get("from", ""))
            if not address:
                log.warning("Could not extract address from: %r", email.get("from", ""))
                continue

            subject = email.get("subject", "")
            body = email.get("body", "")

            log.info("[%d/%d] %s | subject=%r", i, len(emails), address, subject)
            category = classify_with_llm(subject, body)
            log.info("  -> %s", category)

            append_progress(email_id, address, category)
            address_data[address]["count"] += 1
            address_data[address]["classifications"].add(category)
            processed_ids.add(email_id)
            total_new += 1

    log.info("Classified %d new emails. Total processed: %d across %d unique addresses.",
             total_new, len(processed_ids), len(address_data))

    log.info("Generating output files...")
    resolve_and_write(address_data)
    log.info("Done.")


def run_finalize():
    """Regenerate output files from the existing progress file without calling the LLM."""
    log.info("Finalizing from checkpoint: %s", PROGRESS_FILE)
    address_data, processed_ids = load_progress()
    if not processed_ids:
        log.error("No progress file found at %s — nothing to finalize.", PROGRESS_FILE)
        sys.exit(1)
    log.info("Loaded %d emails across %d unique addresses.", len(processed_ids), len(address_data))
    resolve_and_write(address_data)
    log.info("Done.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Email classifier")
    parser.add_argument(
        "--finalize",
        action="store_true",
        help="Regenerate output files from the progress checkpoint without running the LLM",
    )
    args = parser.parse_args()

    if args.finalize:
        run_finalize()
    else:
        run_classify()
