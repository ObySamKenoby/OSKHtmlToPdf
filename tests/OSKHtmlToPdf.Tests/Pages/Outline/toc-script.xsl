<?xml version="1.0" encoding="utf-8"?>
<!-- Style sheet with an embedded script, disabled by the converter -->
<xsl:stylesheet version="1.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
    xmlns:msxsl="urn:schemas-microsoft-com:xslt" xmlns:user="urn:oskhtmltopdf-tests">
  <msxsl:script language="C#" implements-prefix="user">
    public string Hello() { return "Script"; }
  </msxsl:script>
  <xsl:output method="html"/>
  <xsl:template match="/">
    <html><body><p><xsl:value-of select="user:Hello()"/></p></body></html>
  </xsl:template>
</xsl:stylesheet>
