<?xml version="1.0" encoding="utf-8"?>
<!-- Style sheet of the tests of the access to the local files: an image of its folder and one outside it -->
<xsl:stylesheet version="1.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:o="http://wkhtmltopdf.org/outline"
    exclude-result-prefixes="o">
  <xsl:output method="html" encoding="utf-8" doctype-system="about:legacy-compat"/>
  <xsl:template match="/o:outline">
    <html>
      <head>
        <title>Network table of contents</title>
      </head>
      <body>
        <p>NETWORK-TOC</p>
        <img src="image.svg" width="30" height="15" alt=""/>
        <img src="../Loading/image.svg" width="30" height="15" alt=""/>
      </body>
    </html>
  </xsl:template>
</xsl:stylesheet>
